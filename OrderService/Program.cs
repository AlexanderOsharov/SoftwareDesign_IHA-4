using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using OrderService.Hubs;
using OrderService.Models;
using OrderService.Repositories;
using OrderService.Services;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// Конфигурация
var connectionString = Environment.GetEnvironmentVariable("DB_CONNECTION")
                       ?? "Host=postgres;Database=onlinestore;Username=storeuser;Password=securepassword123";

// Добавляем контроллеры
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// База данных
builder.Services.AddDbContext<OrderDbContext>(opt => 
{
    opt.UseNpgsql(connectionString);
    opt.EnableSensitiveDataLogging(builder.Environment.IsDevelopment());
});

// SignalR
builder.Services.AddSignalR();

// Репозитории
builder.Services.AddScoped<OrderRepository>();
builder.Services.AddScoped<OutboxRepository>();

// Kafka Services
builder.Services.AddHostedService<KafkaOrderConsumer>(); // Добавляем консьюмер
builder.Services.AddHostedService<OutboxPublisher>();

// Health Checks
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgres", tags: new[] { "ready" })
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: new[] { "ready" });

var app = builder.Build();

// 🔥 ВАЖНО: Применяем миграции при старте
try
{
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    
    // Ждем немного перед применением миграций
    await Task.Delay(2000);
    
    // Проверяем, можно ли подключиться к БД
    if (await context.Database.CanConnectAsync())
    {
        await context.Database.MigrateAsync();
        app.Logger.LogInformation("✅ Migrations applied successfully");
    }
    else
    {
        app.Logger.LogError("❌ Cannot connect to database");
        throw new InvalidOperationException("Cannot connect to database");
    }
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "❌ Failed to apply EF Core migrations");
    await Task.Delay(5000);
    // Пробуем еще раз
    try
    {
        using var scope = app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        await context.Database.MigrateAsync();
        app.Logger.LogInformation("✅ Migrations applied on second attempt");
    }
    catch (Exception ex2)
    {
        app.Logger.LogCritical(ex2, "❌ CRITICAL: Failed to apply migrations after retry");
        throw;
    }
}

// Middleware
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseRouting();

// Endpoints
app.UseEndpoints(endpoints =>
{
    endpoints.MapControllers();
    endpoints.MapHub<OrderStatusHub>("/hubs/orderstatus");
});

// Health checks
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});

app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => true,
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});

// Простые endpoints
app.MapGet("/", () => "Order Service is running");
app.MapGet("/health/live", () => Results.Ok(new { status = "Live", timestamp = DateTime.UtcNow }));

app.Logger.LogInformation("🚀 Order Service starting...");
app.Run();