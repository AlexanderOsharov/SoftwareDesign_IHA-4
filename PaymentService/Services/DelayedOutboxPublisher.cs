using Microsoft.Extensions.Options;
using PaymentService.Repositories;

namespace PaymentService.Services;

public class DelayedOutboxPublisher : BackgroundService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<DelayedOutboxPublisher> _logger;
    private readonly KafkaOptions _kafkaOptions;

    public DelayedOutboxPublisher(
        IServiceScopeFactory serviceScopeFactory,
        ILogger<DelayedOutboxPublisher> logger,
        IOptions<KafkaOptions> kafkaOptions)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
        _kafkaOptions = kafkaOptions.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Ждем 45 секунд перед стартом, чтобы основные сервисы поднялись
        _logger.LogInformation("Waiting 45 seconds before starting outbox publisher...");
        await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);

        _logger.LogInformation("Starting outbox publisher...");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var outboxRepo = scope.ServiceProvider.GetRequiredService<OutboxRepository>();
                var kafkaProducer = scope.ServiceProvider.GetRequiredService<IKafkaProducerService>();

                var messages = await outboxRepo.GetUndispatchedAsync(10);
                foreach (var msg in messages)
                {
                    try
                    {
                        await kafkaProducer.ProduceAsync("payment-events", 
                            msg.Id.ToString(), 
                            msg.Payload, 
                            new Dictionary<string, string> { ["type"] = msg.EventType }, 
                            stoppingToken);

                        await outboxRepo.MarkAsDispatchedAsync(msg.Id);
                        _logger.LogDebug("Dispatched outbox message {Id}", msg.Id);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to dispatch outbox message {Id}", msg.Id);
                        // Не прерываем цикл, продолжаем с другими сообщениями
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in outbox publisher loop");
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}