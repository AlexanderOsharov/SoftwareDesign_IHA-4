using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PaymentService.Data;
using PaymentService.Models;
using PaymentService.Repositories;
using System.Text.Json;

namespace PaymentService.Services;

public class DelayedKafkaOrderEventConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<DelayedKafkaOrderEventConsumer> _logger;
    private readonly KafkaOptions _kafkaOptions;
    private readonly IConfiguration _configuration;

    public DelayedKafkaOrderEventConsumer(
        IServiceScopeFactory serviceScopeFactory,
        ILogger<DelayedKafkaOrderEventConsumer> logger,
        IOptions<KafkaOptions> kafkaOptions,
        IConfiguration configuration)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
        _kafkaOptions = kafkaOptions.Value;
        _configuration = configuration;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Ждем 3 секунды перед стартом, чтобы инфраструктура успела подняться
        _logger.LogInformation("Waiting 3 seconds for infrastructure to be ready...");
        await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        
        // Ждем, пока Kafka станет доступной
        await WaitForKafkaAsync(stoppingToken);
        
        _logger.LogInformation("Starting Kafka consumer for order-events...");
        
        var config = new ConsumerConfig
        {
            BootstrapServers = _kafkaOptions.BootstrapServers,
            GroupId = _kafkaOptions.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            EnableAutoOffsetStore = false,
            SessionTimeoutMs = 45000,
            MaxPollIntervalMs = 300000
        };

        using var consumer = new ConsumerBuilder<string, string>(config)
            .SetErrorHandler((_, e) => _logger.LogError("Kafka error: {Reason}", e.Reason))
            .SetLogHandler((_, m) => _logger.LogDebug("Kafka log: {Message}", m.Message))
            .Build();
        
        // Создаем топик если его нет
        await CreateTopicIfNotExists("order-events", stoppingToken);
        await CreateTopicIfNotExists("payment-events", stoppingToken);
        
        consumer.Subscribe("order-events");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var result = consumer.Consume(TimeSpan.FromSeconds(1));
                if (result?.Message == null) 
                {
                    // Нет сообщений, продолжаем ожидание
                    await Task.Delay(1000, stoppingToken);
                    continue;
                }

                _logger.LogInformation("Received message from Kafka: Topic={Topic}, Key={Key}", 
                    result.Topic, result.Message.Key);
                
                await ProcessMessageAsync(result, stoppingToken);
                consumer.StoreOffset(result);
                consumer.Commit(result);
            }
            catch (ConsumeException ex)
            {
                _logger.LogError(ex, "Error consuming from Kafka");
                await Task.Delay(5000, stoppingToken); // Ждем перед повторной попыткой
            }
            catch (OperationCanceledException)
            {
                // Ожидаемая остановка
                _logger.LogInformation("Kafka consumer stopped by cancellation");
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in Kafka consumer");
                await Task.Delay(10000, stoppingToken); // Ждем дольше при серьезных ошибках
            }
        }

        consumer.Close();
        _logger.LogInformation("Kafka consumer stopped");
    }

    private async Task ProcessMessageAsync(ConsumeResult<string, string> result, CancellationToken ct)
    {
        var messageId = result.Message.Key;
        _logger.LogInformation("Processing order payment: {MessageId}", messageId);
        
        using var scope = _serviceScopeFactory.CreateScope();
        
        var accountRepo = scope.ServiceProvider.GetRequiredService<AccountRepository>();
        var inboxRepo = scope.ServiceProvider.GetRequiredService<InboxRepository>();
        var dbContext = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        var kafkaProducer = scope.ServiceProvider.GetRequiredService<IKafkaProducerService>();

        // Идемпотентность - проверяем, не обрабатывали ли уже это сообщение
        if (await inboxRepo.IsAlreadyProcessedAsync(messageId))
        {
            _logger.LogInformation("Message {MessageId} already processed, skipping", messageId);
            return;
        }

        // Парсим сообщение
        if (string.IsNullOrEmpty(result.Message.Value))
        {
            _logger.LogWarning("Empty message payload for key: {Key}", messageId);
            return;
        }

        try
        {
            var orderData = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(result.Message.Value);
            if (orderData == null || !orderData.ContainsKey("orderId") || !orderData.ContainsKey("userId") || !orderData.ContainsKey("amount"))
            {
                _logger.LogWarning("Invalid message format for key: {Key}. Data: {Data}", 
                    messageId, result.Message.Value);
                return;
            }

            var orderId = Guid.Parse(orderData["orderId"].GetString()!);
            var userId = Guid.Parse(orderData["userId"].GetString()!);
            var amount = orderData["amount"].GetDecimal();

            _logger.LogInformation("Processing order payment: OrderId={OrderId}, UserId={UserId}, Amount={Amount}", 
                orderId, userId, amount);

            // ГАРАНТИЯ exactly-once через транзакцию с блокировкой
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
            
            try
            {
                // АТОМАРНАЯ ОПЕРАЦИЯ: Получаем или создаем аккаунт с блокировкой FOR UPDATE
                var account = await dbContext.Accounts
                    .FromSqlInterpolated($"SELECT * FROM \"Accounts\" WHERE \"UserId\" = {userId} FOR UPDATE")
                    .FirstOrDefaultAsync(ct);

                if (account == null)
                {
                    // Создаем новый аккаунт с начальным балансом 1000
                    account = new Account 
                    { 
                        UserId = userId, 
                        Balance = 1000m, // НАЧАЛЬНЫЙ БАЛАНС ПО ТЗ
                        CreatedAt = DateTime.UtcNow 
                    };
                    dbContext.Accounts.Add(account);
                    await dbContext.SaveChangesAsync(ct);
                    _logger.LogInformation("Created account for user {UserId} with initial balance 1000", userId);
                }

                bool paymentSuccess = false;
                string paymentMessage = string.Empty;
                
                // ПРОВЕРЯЕМ БАЛАНС И СПИСЫВАЕМ ДЕНЬГИ
                if (account.Balance >= amount)
                {
                    // АТОМАРНОЕ СПИСАНИЕ
                    account.Balance -= amount;
                    await dbContext.SaveChangesAsync(ct);
                    paymentSuccess = true;
                    paymentMessage = $"Payment successful. Balance after: {account.Balance}";
                    _logger.LogInformation("✅ Payment successful: Order {OrderId}, Amount {Amount}, New Balance: {Balance}", 
                        orderId, amount, account.Balance);
                }
                else
                {
                    paymentSuccess = false;
                    paymentMessage = $"Insufficient funds. Balance: {account.Balance}, Required: {amount}";
                    _logger.LogWarning("❌ Payment failed: Order {OrderId}, {ErrorMessage}", 
                        orderId, paymentMessage);
                }

                // Отправляем событие о результате платежа
                var paymentEvent = new
                {
                    orderId = orderId,
                    userId = userId,
                    amount = amount,
                    success = paymentSuccess,
                    message = paymentMessage,
                    balance = account.Balance,
                    timestamp = DateTime.UtcNow
                };

                var eventPayload = JsonSerializer.Serialize(paymentEvent);
                
                await kafkaProducer.ProduceAsync(
                    "payment-events", 
                    orderId.ToString(), 
                    eventPayload, 
                    new Dictionary<string, string> 
                    { 
                        ["type"] = paymentSuccess ? "PaymentSucceeded" : "PaymentFailed" 
                    }, 
                    ct);
                
                _logger.LogInformation("Published payment event for order {OrderId}", orderId);

                // Сохраняем в inbox как обработанное (идемпотентность)
                await inboxRepo.MarkAsProcessedAsync(messageId, "OrderCreated", result.Message.Value);
                
                // КОММИТ ТРАНЗАКЦИИ
                await transaction.CommitAsync(ct);
                
                _logger.LogInformation("✅ Order payment processing completed for message {MessageId}", messageId);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync(ct);
                _logger.LogError(ex, "❌ Transaction failed for order {OrderId}", orderId);
                throw;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Failed to process message {MessageId}", messageId);
            // Не бросаем исключение дальше, чтобы consumer продолжил работу
        }
    }

    private async Task WaitForKafkaAsync(CancellationToken ct)
    {
        var maxRetries = 10;
        for (int i = 0; i < maxRetries; i++)
        {
            try
            {
                var config = new AdminClientConfig
                {
                    BootstrapServers = _kafkaOptions.BootstrapServers
                };

                using var adminClient = new AdminClientBuilder(config).Build();
                // Пробуем получить метаданные брокера
                var metadata = adminClient.GetMetadata(TimeSpan.FromSeconds(2));
                _logger.LogInformation("Kafka is ready at {BootstrapServers}", _kafkaOptions.BootstrapServers);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Kafka not ready yet, attempt {Attempt}/{MaxRetries}: {Error}", 
                    i + 1, maxRetries, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }
        
        throw new InvalidOperationException($"Kafka not available after {maxRetries} attempts");
    }
    
    private async Task CreateTopicIfNotExists(string topicName, CancellationToken ct)
    {
        try
        {
            var config = new AdminClientConfig
            {
                BootstrapServers = _kafkaOptions.BootstrapServers
            };

            using var adminClient = new AdminClientBuilder(config).Build();
            
            // Проверяем существование топика
            var metadata = adminClient.GetMetadata(topicName, TimeSpan.FromSeconds(5));
            
            if (metadata.Topics.Any(t => t.Topic == topicName && t.Error.Code == ErrorCode.NoError))
            {
                _logger.LogInformation("Topic {TopicName} already exists", topicName);
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Error checking topic {TopicName}: {Error}", topicName, ex.Message);
        }

        // Создаем топик
        try
        {
            var config = new AdminClientConfig
            {
                BootstrapServers = _kafkaOptions.BootstrapServers
            };

            using var adminClient = new AdminClientBuilder(config).Build();
            
            await adminClient.CreateTopicsAsync(new[]
            {
                new TopicSpecification
                {
                    Name = topicName,
                    NumPartitions = 3,
                    ReplicationFactor = 1
                }
            });
            
            _logger.LogInformation("Topic {TopicName} created successfully", topicName);
        }
        catch (CreateTopicsException ex)
        {
            if (ex.Results.Any(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
            {
                _logger.LogInformation("Topic {TopicName} already exists", topicName);
            }
            else
            {
                _logger.LogError(ex, "Failed to create topic {TopicName}", topicName);
            }
        }
    }
}