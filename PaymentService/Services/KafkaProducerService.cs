using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace PaymentService.Services;

public interface IKafkaProducerService : IDisposable
{
    Task ProduceAsync(string topic, string key, string value, 
        Dictionary<string, string>? headers = null, 
        CancellationToken ct = default);
}

public class KafkaProducerService : IKafkaProducerService
{
    private readonly IProducer<string, string> _producer;
    private readonly ILogger<KafkaProducerService> _logger;
    private bool _disposed = false;

    public KafkaProducerService(IOptions<KafkaOptions> kafkaOptions, ILogger<KafkaProducerService> logger)
    {
        _logger = logger;
        var config = new ProducerConfig
        {
            BootstrapServers = kafkaOptions.Value.BootstrapServers,
            MessageTimeoutMs = 5000,
            RequestTimeoutMs = 5000,
            DeliveryReportFields = "none"
        };

        _producer = new ProducerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => logger.LogError("Producer error: {Reason}", e.Reason))
            .Build();
        
        _logger.LogInformation("Kafka producer initialized for {BootstrapServers}", 
            kafkaOptions.Value.BootstrapServers);
    }

    public async Task ProduceAsync(string topic, string key, string value, 
        Dictionary<string, string>? headers = null, 
        CancellationToken ct = default)
    {
        var message = new Message<string, string>
        {
            Key = key,
            Value = value
        };

        if (headers != null && headers.Any())
        {
            message.Headers = new Headers();
            foreach (var header in headers)
            {
                message.Headers.Add(header.Key, Encoding.UTF8.GetBytes(header.Value));
            }
        }

        try
        {
            var deliveryResult = await _producer.ProduceAsync(topic, message, ct);
            _logger.LogDebug("Message delivered to {Topic} [{Partition}] at offset {Offset}", 
                deliveryResult.Topic, deliveryResult.Partition, deliveryResult.Offset);
        }
        catch (ProduceException<string, string> ex)
        {
            _logger.LogError(ex, "Failed to produce message to {Topic}: {Error}", topic, ex.Error.Reason);
            throw;
        }
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _producer?.Flush(TimeSpan.FromSeconds(5));
            _producer?.Dispose();
            _logger.LogInformation("Kafka producer disposed");
        }
    }
}