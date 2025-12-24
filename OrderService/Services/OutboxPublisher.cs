using Confluent.Kafka;
using Microsoft.Extensions.Options;
using OrderService.Repositories;
using System.Text.Json;

namespace OrderService.Services;

public class OutboxPublisher : BackgroundService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IProducer<string, string> _producer;
    private readonly ILogger<OutboxPublisher> _logger;
    private readonly string _bootstrapServers;

    public OutboxPublisher(
        IServiceScopeFactory serviceScopeFactory,
        ILogger<OutboxPublisher> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
        
        // Получаем настройки Kafka из переменных окружения
        _bootstrapServers = Environment.GetEnvironmentVariable("KAFKA_BOOTSTRAP_SERVERS") 
            ?? "kafka:9092";
            
        var config = new ProducerConfig
        {
            BootstrapServers = _bootstrapServers,
            MessageTimeoutMs = 5000,
            RequestTimeoutMs = 5000,
            SocketTimeoutMs = 5000,
            MessageSendMaxRetries = 3,
            RetryBackoffMs = 1000,
            EnableIdempotence = true,
            Acks = Acks.All
        };
        
        _logger.LogInformation("Kafka producer config: BootstrapServers={BootstrapServers}", 
            _bootstrapServers);
            
        _producer = new ProducerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => 
                _logger.LogError("Kafka producer error: {Reason}", e.Reason))
            .SetLogHandler((_, m) => 
                _logger.LogDebug("Kafka producer log: {Message}", m.Message))
            .Build();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("OutboxPublisher started. Waiting for Kafka...");
        
        // Ждем, пока Kafka станет доступной
        await WaitForKafkaAsync(stoppingToken);
        
        _logger.LogInformation("OutboxPublisher: Kafka is ready, starting message dispatch...");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var outboxRepo = scope.ServiceProvider.GetRequiredService<OutboxRepository>();
                
                var messages = await outboxRepo.GetUndispatchedAsync(10);
                
                _logger.LogDebug("Found {Count} undispatched messages", messages.Count);
                
                foreach (var msg in messages)
                {
                    try
                    {
                        _logger.LogInformation("Dispatching outbox message {Id} to Kafka: {EventType}", 
                            msg.Id, msg.EventType);
                        
                        var result = await _producer.ProduceAsync("order-events", new Message<string, string>
                        {
                            Key = msg.Id.ToString(),
                            Value = msg.Payload
                        }, stoppingToken);

                        _logger.LogInformation("✅ Message {Id} delivered to Kafka. Topic: {Topic}, Partition: {Partition}, Offset: {Offset}", 
                            msg.Id, result.Topic, result.Partition, result.Offset.Value);
                            
                        await outboxRepo.MarkAsDispatchedAsync(msg.Id);
                    }
                    catch (ProduceException<string, string> ex)
                    {
                        _logger.LogError(ex, "❌ Failed to dispatch outbox message {Id} to Kafka. Error: {Error}", 
                            msg.Id, ex.Error.Reason);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "❌ Unexpected error dispatching message {Id}", msg.Id);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in outbox publisher loop");
            }

            await Task.Delay(2000, stoppingToken);
        }
        
        _producer.Flush(TimeSpan.FromSeconds(5));
        _logger.LogInformation("OutboxPublisher stopped");
    }

    private async Task WaitForKafkaAsync(CancellationToken ct)
    {
        var maxRetries = 30;
        for (int i = 0; i < maxRetries; i++)
        {
            try
            {
                using var admin = new AdminClientBuilder(new AdminClientConfig
                {
                    BootstrapServers = _bootstrapServers
                }).Build();

                admin.GetMetadata(TimeSpan.FromSeconds(2));
                _logger.LogInformation("✅ Kafka is ready at {Servers}", _bootstrapServers);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Kafka not ready (attempt {Attempt}/{MaxRetries}): {Error}", 
                    i + 1, maxRetries, ex.Message);
                await Task.Delay(2000, ct);
            }
        }

        throw new InvalidOperationException($"Kafka not available after {maxRetries} attempts");
    }
}