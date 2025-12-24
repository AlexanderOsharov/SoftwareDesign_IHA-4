using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PaymentService.Data;
using PaymentService.Repositories;
using System.Text.Json;
using Confluent.Kafka;

namespace PaymentService.Services;

public class PaymentRetryService : BackgroundService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<PaymentRetryService> _logger;
    private readonly HttpClient _httpClient;
    private readonly TimeSpan _retryInterval = TimeSpan.FromSeconds(15);

    public PaymentRetryService(
        IServiceScopeFactory serviceScopeFactory,
        ILogger<PaymentRetryService> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
        
        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(Environment.GetEnvironmentVariable("ORDER_SERVICE_URL") 
                ?? "http://order-service:80"),
            Timeout = TimeSpan.FromSeconds(30)
        };
        
        _logger.LogInformation("PaymentRetryService initialized. OrderService URL: {Url}", 
            _httpClient.BaseAddress);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("🚀 Payment Retry Service started");
        
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
        
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogDebug("🔄 Checking for orders waiting for funds...");
                await ProcessWaitingForFundsOrdersAsync(stoppingToken);
                await Task.Delay(_retryInterval, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error in payment retry service");
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
    }

    private async Task ProcessWaitingForFundsOrdersAsync(CancellationToken ct)
    {
        try
        {
            var response = await _httpClient.GetAsync("/orders/status/WaitingForFunds", ct);
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("⚠️ Failed to get waiting orders: {StatusCode} - {Reason}", 
                    response.StatusCode, response.ReasonPhrase);
                
                var testResponse = await _httpClient.GetAsync("/", ct);
                _logger.LogInformation("OrderService is {(status)}", 
                    testResponse.IsSuccessStatusCode ? "reachable" : "unreachable");
                
                return;
            }
            
            var responseContent = await response.Content.ReadAsStringAsync(ct);
            var waitingOrders = JsonSerializer.Deserialize<List<WaitingOrder>>(responseContent);
            
            if (waitingOrders == null || !waitingOrders.Any())
            {
                _logger.LogDebug("📭 No orders in WaitingForFunds status");
                return;
            }
            
            _logger.LogInformation("📦 Found {Count} orders waiting for funds", waitingOrders.Count);
            
            using var scope = _serviceScopeFactory.CreateScope();
            var accountRepo = scope.ServiceProvider.GetRequiredService<AccountRepository>();
            var dbContext = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
            
            var ordersByUser = waitingOrders.GroupBy(o => o.UserId);
            
            foreach (var userGroup in ordersByUser)
            {
                var userId = userGroup.Key;
                
                try
                {
                    await accountRepo.EnsureAccountExistsAsync(userId);
                    var balance = await accountRepo.GetBalanceAsync(userId);
                    
                    _logger.LogDebug("👤 User {UserId}, balance: {Balance}", userId, balance);
                    
                    foreach (var order in userGroup.OrderBy(o => o.CreatedAt))
                    {
                        if (balance >= order.Amount)
                        {
                            _logger.LogInformation("💳 Attempting auto-payment for order {OrderId}, amount {Amount}", 
                                order.Id, order.Amount);
                            
                            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
                            
                            try
                            {
                                var account = await dbContext.Accounts
                                    .FirstOrDefaultAsync(a => a.UserId == userId, ct);
                                
                                if (account != null && account.Balance >= order.Amount)
                                {
                                    account.Balance -= order.Amount;
                                    balance -= order.Amount;
                                    await dbContext.SaveChangesAsync(ct);
                                    
                                    await SendPaymentSuccessEventAsync(
                                        order.Id, userId, order.Amount, account.Balance, ct);
                                    
                                    await transaction.CommitAsync(ct);
                                    
                                    _logger.LogInformation("✅ Auto-payment succeeded for order {OrderId}", order.Id);
                                }
                                else
                                {
                                    await transaction.RollbackAsync(ct);
                                    _logger.LogWarning("⚠️ Balance changed during processing for order {OrderId}", 
                                        order.Id);
                                    break;
                                }
                            }
                            catch (Exception ex)
                            {
                                await transaction.RollbackAsync(ct);
                                _logger.LogError(ex, "❌ Failed to process order {OrderId}", order.Id);
                            }
                        }
                        else
                        {
                            _logger.LogDebug("💰 Insufficient funds for order {OrderId}: need {Amount}, have {Balance}", 
                                order.Id, order.Amount, balance);
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ Error processing orders for user {UserId}", userId);
                }
            }
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "🌐 Network error connecting to OrderService");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "💥 Unexpected error in ProcessWaitingForFundsOrdersAsync");
        }
    }

    private async Task SendPaymentSuccessEventAsync(
        Guid orderId, 
        Guid userId, 
        decimal amount, 
        decimal balance, 
        CancellationToken ct)
    {
        try
        {
            var bootstrapServers = Environment.GetEnvironmentVariable("KAFKA_BOOTSTRAP_SERVERS") 
                ?? "kafka:9092";
            
            var config = new ProducerConfig
            {
                BootstrapServers = bootstrapServers,
                MessageTimeoutMs = 5000,
                Acks = Acks.All
            };
            
            using var producer = new ProducerBuilder<string, string>(config)
                .SetErrorHandler((_, e) => 
                    _logger.LogError("Kafka error: {Reason}", e.Reason))
                .Build();

            var successEvent = new
            {
                orderId = orderId.ToString(),
                userId = userId.ToString(),
                amount = amount,
                success = true,
                message = "Auto-payment successful after funds appeared",
                balance = balance,
                timestamp = DateTime.UtcNow,
                retry = true
            };
            
            var payload = JsonSerializer.Serialize(successEvent);
            
            var result = await producer.ProduceAsync("payment-events",
                new Message<string, string>
                {
                    Key = orderId.ToString(),
                    Value = payload
                }, ct);
            
            _logger.LogDebug("📤 Payment success event sent to Kafka: topic {Topic}, offset {Offset}", 
                result.Topic, result.Offset.Value);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Failed to send payment success event for order {OrderId}", orderId);
            throw;
        }
    }
}

// DTO
public class WaitingOrder
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
}