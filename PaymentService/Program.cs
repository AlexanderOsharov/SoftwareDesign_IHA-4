using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentService;
using PaymentService.Data;
using PaymentService.Repositories;
using PaymentService.Services;
using Serilog;
using Polly;
using Polly.Retry;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using HealthChecks.UI.Client;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration));

// Configuration
var connectionString = Environment.GetEnvironmentVariable("DB_CONNECTION")
                       ?? "Host=postgres;Database=onlinestore;Username=storeuser;Password=securepassword123";

// Services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHostedService<CompensationService>();
builder.Services.AddHostedService<PaymentRetryService>();

// Конфигурация Kafka
builder.Services.Configure<KafkaOptions>(
    builder.Configuration.GetSection("Kafka"));

builder.Services.AddDbContext<PaymentDbContext>(opt => opt.UseNpgsql(connectionString));

// Репозитории
builder.Services.AddScoped<AccountRepository>();
builder.Services.AddScoped<InboxRepository>();
builder.Services.AddScoped<OutboxRepository>();

// Kafka
builder.Services.AddSingleton<IKafkaProducerService, KafkaProducerService>();
builder.Services.AddHostedService<DelayedKafkaOrderEventConsumer>();
builder.Services.AddHostedService<DelayedOutboxPublisher>();

// Health Checks
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgresql", tags: ["ready"])
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["ready"]);

var app = builder.Build();

// ПРИМЕНИТЬ МИГРАЦИИ ИЛИ УПАСТЬ
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    context.Database.Migrate(); // Блокирующий вызов, без async (гарантирует инициализацию)
    app.Logger.LogInformation("✅ Payment DB: migrations applied, tables ready");
}

// Middleware
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRouting();

// Map controllers (вместо UseEndpoints)
app.MapControllers();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = h => h.Tags.Contains("ready"),
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});
app.MapGet("/", () => "Payment Service is running");

// Логирование Kafka
var bootstrapServers = Environment.GetEnvironmentVariable("KAFKA_BOOTSTRAP_SERVERS") ?? "kafka:9092";
app.Logger.LogInformation("Kafka Bootstrap Servers: {BootstrapServers}", bootstrapServers);

app.Run();