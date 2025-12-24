using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using OrderService.Hubs;
using OrderService.Models;
using OrderService.Repositories;
using System.Text.Json;

namespace OrderService.Services;

public class KafkaOrderConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<KafkaOrderConsumer> _logger;
    private readonly IConfiguration _configuration;
    private readonly IHubContext<OrderStatusHub> _hubContext;

    public KafkaOrderConsumer(
        IServiceScopeFactory scopeFactory,
        ILogger<KafkaOrderConsumer> logger,
        IConfiguration configuration,
        IHubContext<OrderStatusHub> hubContext)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _configuration = configuration;
        _hubContext = hubContext;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("KafkaOrderConsumer: waiting 5s before start...");
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

            var bootstrapServers =
                Environment.GetEnvironmentVariable("KAFKA_BOOTSTRAP_SERVERS")
                ?? "kafka:9092";

            await WaitForKafkaAsync(bootstrapServers, stoppingToken);

            var config = new ConsumerConfig
            {
                BootstrapServers = bootstrapServers,
                GroupId = "order-service-payment-events",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            using var consumer = new ConsumerBuilder<string, string>(config)
                .SetErrorHandler((_, e) =>
                    _logger.LogError("Kafka error: {Reason}", e.Reason))
                .Build();

            consumer.Subscribe("payment-events");

            _logger.LogInformation("KafkaOrderConsumer started listening to payment-events");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = consumer.Consume(stoppingToken);
                    if (result?.Message == null)
                        continue;

                    _logger.LogInformation("Received payment event: {Key}", result.Message.Key);
                    await HandlePaymentEventAsync(result.Message.Value, stoppingToken);
                    consumer.Commit(result);
                }
                catch (ConsumeException ex)
                {
                    _logger.LogError(ex, "Kafka consume error");
                    await Task.Delay(1000, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unexpected consumer error");
                    await Task.Delay(2000, stoppingToken);
                }
            }

            consumer.Close();
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("KafkaOrderConsumer stopped");
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "KafkaOrderConsumer crashed");
            throw;
        }
    }

    private async Task HandlePaymentEventAsync(string payload, CancellationToken ct)
    {
        try
        {
            using var doc = JsonSerializer.Deserialize<JsonDocument>(payload);
            if (doc == null) return;
        
            var data = doc.RootElement;
       
            if (!data.TryGetProperty("orderId", out var orderIdElement) ||
                !data.TryGetProperty("success", out var successElement))
                return;

            var orderIdStr = orderIdElement.GetString();
            var success = successElement.GetBoolean();
        
            if (string.IsNullOrEmpty(orderIdStr)) return;
        
            var orderId = Guid.Parse(orderIdStr);
        
            var message = data.TryGetProperty("message", out var msgElement) 
                ? msgElement.GetString() ?? string.Empty
                : string.Empty;
            
            var amount = data.TryGetProperty("amount", out var amtElement) && amtElement.ValueKind == JsonValueKind.Number
                ? amtElement.GetDecimal()
                : 0;
            
            var balance = data.TryGetProperty("balance", out var balElement) && balElement.ValueKind == JsonValueKind.Number
                ? balElement.GetDecimal()
                : 0;
            
            var isRetry = data.TryGetProperty("retry", out var retryElement) && retryElement.ValueKind == JsonValueKind.True;

            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<OrderRepository>();

            var newStatus = success ? OrderStatus.Finished : 
                           isRetry && message.Contains("Insufficient funds") ? OrderStatus.WaitingForFunds : 
                           OrderStatus.PaymentFailed;
        
            await repo.UpdateStatusAsync(orderId, newStatus);

            _logger.LogInformation("Order {OrderId} status updated to {Status}. Message: {Message}",
                orderId, newStatus, message);

            string statusMessage = newStatus switch
            {
                OrderStatus.Finished => "✅ Оплата успешно завершена",
                OrderStatus.WaitingForFunds => "⏳ Ожидание пополнения баланса",
                OrderStatus.PaymentFailed => $"❌ Ошибка оплаты: {message}",
                _ => "Статус обновлен"
            };

            // ✅ Отправляем уведомление через SignalR о статусе заказа
            await _hubContext.Clients.Group(orderId.ToString()).SendAsync(
                "OrderStatusChanged", 
                JsonSerializer.Serialize(new
                {
                    orderId = orderId.ToString(),
                    status = newStatus.ToString(),
                    message = statusMessage,
                    timestamp = DateTime.UtcNow,
                    amount = amount,
                    requiresAction = newStatus == OrderStatus.WaitingForFunds
                }));

            // ✅ Отправляем отдельное уведомление о платеже
            await _hubContext.Clients.Group(orderId.ToString()).SendAsync(
                "PaymentCompleted",
                JsonSerializer.Serialize(new
                {
                    orderId = orderId.ToString(),
                    success = success,
                    amount = amount,
                    message = message,
                    balance = balance,
                    timestamp = DateTime.UtcNow
                }));

            await OrderStatusHub.NotifyOrderStatusChanged(_hubContext, orderId, newStatus, statusMessage);
            await OrderStatusHub.NotifyPaymentCompleted(_hubContext, orderId, success, amount, balance, message);

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling payment event");
            throw;
        }
    }

    private async Task WaitForKafkaAsync(string bootstrapServers, CancellationToken ct)
    {
        for (int i = 1; i <= 15; i++)
        {
            try
            {
                using var admin = new AdminClientBuilder(new AdminClientConfig
                {
                    BootstrapServers = bootstrapServers
                }).Build();

                admin.GetMetadata(TimeSpan.FromSeconds(3));
                _logger.LogInformation("Kafka is ready at {Servers}", bootstrapServers);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "Kafka not ready (attempt {Attempt}/15): {Error}",
                    i, ex.Message);
                await Task.Delay(1000, ct);
            }
        }

        throw new InvalidOperationException("Kafka not available after 15 attempts");
    }
}