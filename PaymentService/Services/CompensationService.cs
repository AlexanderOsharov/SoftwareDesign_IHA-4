using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PaymentService.Repositories;
using System.Text.Json;

namespace PaymentService.Services;

public class CompensationService : BackgroundService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<CompensationService> _logger;
    private readonly string _bootstrapServers;

    public CompensationService(
        IServiceScopeFactory serviceScopeFactory,
        ILogger<CompensationService> logger,
        IConfiguration configuration)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
        _bootstrapServers = configuration["Kafka:BootstrapServers"] ?? "kafka:9092";
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Compensation Service started");
        
        var config = new ConsumerConfig
        {
            BootstrapServers = _bootstrapServers,
            GroupId = "compensation-service-group",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        };

        using var consumer = new ConsumerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => _logger.LogError("Kafka error in compensation: {Reason}", e.Reason))
            .Build();

        consumer.Subscribe("payment-compensation");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var result = consumer.Consume(TimeSpan.FromSeconds(1));
                if (result?.Message == null) continue;

                await HandleCompensationEventAsync(result.Message.Value, stoppingToken);
                consumer.Commit(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in compensation service");
                await Task.Delay(5000, stoppingToken);
            }
        }
    }

    private async Task HandleCompensationEventAsync(string payload, CancellationToken ct)
    {
        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(payload);
            if (data == null) return;

            var orderId = data["orderId"].GetString()!;
            var userId = data["userId"].GetString()!;
            var amount = data["amount"].GetDecimal();
            var reason = data["reason"].GetString()!;

            using var scope = _serviceScopeFactory.CreateScope();
            var accountRepo = scope.ServiceProvider.GetRequiredService<AccountRepository>();

            // Возвращаем деньги на счет
            await accountRepo.TopUpAsync(Guid.Parse(userId), amount);
            
            _logger.LogWarning("Compensated order {OrderId}: returned {Amount} to user {UserId}. Reason: {Reason}",
                orderId, amount, userId, reason);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process compensation event");
        }
    }
}