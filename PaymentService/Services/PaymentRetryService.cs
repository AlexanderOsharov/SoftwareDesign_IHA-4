using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PaymentService.Data;
using PaymentService.Models;
using PaymentService.Repositories;
using System.Text.Json;

namespace PaymentService.Services;

public class PaymentRetryService : BackgroundService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<PaymentRetryService> _logger;
    private readonly TimeSpan _retryInterval = TimeSpan.FromMinutes(1); // Чаще проверяем
    private readonly int _maxRetries = 10;

    public PaymentRetryService(
        IServiceScopeFactory serviceScopeFactory,
        ILogger<PaymentRetryService> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Payment Retry Service started");
        
        // Ждем 30 секунд перед первым запуском
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessFailedPaymentsAsync(stoppingToken);
                await Task.Delay(_retryInterval, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in payment retry service");
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
    }

    private async Task ProcessFailedPaymentsAsync(CancellationToken ct)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        var kafkaProducer = scope.ServiceProvider.GetRequiredService<IKafkaProducerService>();
        var accountRepo = scope.ServiceProvider.GetRequiredService<AccountRepository>();

        // Находим недавние неудачные платежи (последние 24 часа)
        var failedPayments = await dbContext.OutboxMessages
            .Where(m => m.DispatchedAt != null && 
                       m.EventType == "PaymentFailed" &&
                       m.OccurredAt > DateTime.UtcNow.AddHours(24))
            .Take(20)
            .ToListAsync(ct);

        _logger.LogInformation("Found {Count} failed payments to retry", failedPayments.Count);

        foreach (var failedPayment in failedPayments)
        {
            try
            {
                var data = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(failedPayment.Payload);
                if (data == null) continue;

                var orderIdStr = data["orderId"].GetString();
                var userIdStr = data["userId"].GetString();
                var amount = data["amount"].GetDecimal();
                
                if (string.IsNullOrEmpty(orderIdStr) || string.IsNullOrEmpty(userIdStr)) continue;
                
                var orderId = Guid.Parse(orderIdStr);
                var userId = Guid.Parse(userIdStr);
                
                _logger.LogInformation("Retrying payment for order {OrderId}, user {UserId}, amount {Amount}", 
                    orderId, userId, amount);
                
                // Проверяем текущий баланс
                await accountRepo.EnsureAccountExistsAsync(userId);
                var balance = await accountRepo.GetBalanceAsync(userId);
                
                if (balance >= amount)
                {
                    // ✅ Деньги появились! Пробуем списать
                    try
                    {
                        using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
                        
                        // Атомарное списание
                        var account = await dbContext.Accounts
                            .FirstOrDefaultAsync(a => a.UserId == userId, ct);
                        
                        if (account != null && account.Balance >= amount)
                        {
                            account.Balance -= amount;
                            await dbContext.SaveChangesAsync(ct);
                            
                            // Отправляем успешное событие
                            var successEvent = new
                            {
                                orderId = orderId,
                                userId = userId,
                                amount = amount,
                                success = true,
                                message = "Payment successful after retry",
                                balance = account.Balance,
                                timestamp = DateTime.UtcNow,
                                retry = true
                            };
                            
                            var payload = JsonSerializer.Serialize(successEvent);
                            
                            await kafkaProducer.ProduceAsync(
                                "payment-events", 
                                orderId.ToString(), 
                                payload, 
                                new Dictionary<string, string> { ["type"] = "PaymentSucceeded" }, 
                                ct);
                            
                            await transaction.CommitAsync(ct);
                            
                            _logger.LogInformation("✅ Successfully retried payment for order {OrderId}", orderId);
                        }
                        else
                        {
                            await transaction.RollbackAsync(ct);
                            _logger.LogInformation("Still insufficient funds for order {OrderId}", orderId);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to retry payment for order {OrderId}", orderId);
                    }
                }
                else
                {
                    _logger.LogDebug("Insufficient funds for order {OrderId}. Balance: {Balance}, Required: {Amount}", 
                        orderId, balance, amount);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process retry for payment {PaymentId}", failedPayment.Id);
            }
        }
    }
}