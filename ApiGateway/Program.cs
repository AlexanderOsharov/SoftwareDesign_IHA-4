using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using HealthChecks.UI.Client;
using Polly;
using ApiGateway.Services;

var builder = WebApplication.CreateBuilder(args);

// Logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();
builder.Logging.SetMinimumLevel(LogLevel.Information);

// Add services
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Health checks
builder.Services.AddHealthChecks()
    .AddUrlGroup(new Uri(Environment.GetEnvironmentVariable("ORDER_SERVICE_URL") 
        ?? "http://order-service:80/health"), name: "order-service")
    .AddUrlGroup(new Uri(Environment.GetEnvironmentVariable("PAYMENT_SERVICE_URL") 
        ?? "http://payment-service:80/health"), name: "payment-service")
    .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["ready"]);

// HTTP clients with retry policy
builder.Services.AddHttpClient("OrderService", client => 
{
    client.BaseAddress = new Uri(Environment.GetEnvironmentVariable("ORDER_SERVICE_URL") 
        ?? "http://order-service:80");
    client.DefaultRequestHeaders.Add("Accept", "application/json");
    client.Timeout = TimeSpan.FromSeconds(60);
})
.AddPolicyHandler(Polly.Policy.TimeoutAsync<HttpResponseMessage>(TimeSpan.FromSeconds(30)));

builder.Services.AddHttpClient("PaymentService", client => 
{
    client.BaseAddress = new Uri(Environment.GetEnvironmentVariable("PAYMENT_SERVICE_URL") 
        ?? "http://payment-service:80");
    client.DefaultRequestHeaders.Add("Accept", "application/json");
    client.Timeout = TimeSpan.FromSeconds(60);
})
.AddPolicyHandler(Polly.Policy.TimeoutAsync<HttpResponseMessage>(TimeSpan.FromSeconds(30)));

// Register services
builder.Services.AddSingleton<OrderService>();
//builder.Services.AddScoped<OrderService>();

var app = builder.Build();

// Configure pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "API Gateway v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseHttpsRedirection();

// Global exception handler
app.UseExceptionHandler(exceptionHandlerApp =>
{
    exceptionHandlerApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        
        var feature = context.Features.Get<IExceptionHandlerPathFeature>();
        var exception = feature?.Error;
        
        await context.Response.WriteAsJsonAsync(new
        {
            error = "Internal server error",
            message = exception?.Message,
            requestId = context.TraceIdentifier
        });
    });
});

// Health endpoints
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => true,
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("ready"),
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = r => r.Tags.Contains("live"),
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});

// Simple endpoints
app.MapGet("/", () => Results.Ok(new 
{ 
    service = "API Gateway",
    status = "running",
    version = "1.0.0",
    timestamp = DateTime.UtcNow
}));

app.MapGet("/version", () => "1.0.0");

// Order service endpoints
app.MapPost("/orders", async (HttpRequest request, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var requestBody = await new StreamReader(request.Body).ReadToEndAsync();
        if (string.IsNullOrEmpty(requestBody))
        {
            return Results.BadRequest(new { error = "Request body is empty" });
        }
        
        var httpClient = httpClientFactory.CreateClient("OrderService");
        var content = new StringContent(requestBody, Encoding.UTF8, "application/json");
        
        var response = await httpClient.PostAsync("/orders", content);
        var responseContent = await response.Content.ReadAsStringAsync();
        
        if (response.IsSuccessStatusCode)
        {
            return Results.Ok(JsonDocument.Parse(responseContent));
        }
        
        return Results.Problem(
            detail: responseContent,
            statusCode: (int)response.StatusCode,
            title: "Order service error");
    }
    catch (Exception ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Internal server error");
    }
});

app.MapGet("/orders/{id:guid}", async (Guid id, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var httpClient = httpClientFactory.CreateClient("OrderService");
        var response = await httpClient.GetAsync($"/orders/{id}");
        var responseContent = await response.Content.ReadAsStringAsync();
        
        if (response.IsSuccessStatusCode)
        {
            return Results.Ok(JsonDocument.Parse(responseContent));
        }
        
        return Results.Problem(
            detail: responseContent,
            statusCode: (int)response.StatusCode,
            title: "Order service error");
    }
    catch (Exception ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Internal server error");
    }
});

app.MapGet("/orders", async (HttpRequest request, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var httpClient = httpClientFactory.CreateClient("OrderService");
        var query = request.QueryString;
        var response = await httpClient.GetAsync($"/orders{query}");
        var responseContent = await response.Content.ReadAsStringAsync();
        
        if (response.IsSuccessStatusCode)
        {
            return Results.Ok(JsonDocument.Parse(responseContent));
        }
        
        return Results.Problem(
            detail: responseContent,
            statusCode: (int)response.StatusCode,
            title: "Order service error");
    }
    catch (Exception ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Internal server error");
    }
});

// Payment service endpoints
app.MapPost("/topup", async (HttpRequest request, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var requestBody = await new StreamReader(request.Body).ReadToEndAsync();
        if (string.IsNullOrEmpty(requestBody))
        {
            return Results.BadRequest(new { error = "Request body is empty" });
        }
        
        var httpClient = httpClientFactory.CreateClient("PaymentService");
        var content = new StringContent(requestBody, Encoding.UTF8, "application/json");
        
        var response = await httpClient.PostAsync("/api/account/topup", content);
        var responseContent = await response.Content.ReadAsStringAsync();
        
        if (response.IsSuccessStatusCode)
        {
            return Results.Ok(JsonDocument.Parse(responseContent));
        }
        
        return Results.Problem(
            detail: responseContent,
            statusCode: (int)response.StatusCode,
            title: "Payment service error");
    }
    catch (Exception ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Internal server error");
    }
});

app.MapGet("/balance", async (HttpRequest request, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        if (!request.Headers.TryGetValue("X-User-Id", out var userIdHeader) || 
            !Guid.TryParse(userIdHeader, out var userId))
        {
            return Results.BadRequest(new { error = "Invalid or missing X-User-Id header" });
        }
        
        var httpClient = httpClientFactory.CreateClient("PaymentService");
        var response = await httpClient.GetAsync($"/api/account/balance/{userId}");
        var responseContent = await response.Content.ReadAsStringAsync();
        
        if (response.IsSuccessStatusCode)
        {
            return Results.Ok(JsonDocument.Parse(responseContent));
        }
        
        return Results.Problem(
            detail: responseContent,
            statusCode: (int)response.StatusCode,
            title: "Payment service error");
    }
    catch (Exception ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Internal server error");
    }
});

app.MapGet("/balance/{userId:guid}", async (Guid userId, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var httpClient = httpClientFactory.CreateClient("PaymentService");
        var response = await httpClient.GetAsync($"/api/account/balance/{userId}");
        var responseContent = await response.Content.ReadAsStringAsync();
        
        if (response.IsSuccessStatusCode)
        {
            return Results.Ok(JsonDocument.Parse(responseContent));
        }
        
        return Results.Problem(
            detail: responseContent,
            statusCode: (int)response.StatusCode,
            title: "Payment service error");
    }
    catch (Exception ex)
    {
        return Results.Problem(
            detail: ex.Message,
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Internal server error");
    }
});

// Graceful shutdown handling
var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
lifetime.ApplicationStopping.Register(() =>
{
    app.Logger.LogInformation("API Gateway is shutting down gracefully...");
});

// Start application
try
{
    app.Logger.LogInformation("Starting API Gateway on port 80");
    app.Run();
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "API Gateway failed to start");
    throw;
}