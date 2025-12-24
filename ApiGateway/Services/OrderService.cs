using System.Text;
using System.Text.Json;

namespace ApiGateway.Services;

public class OrderService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OrderService> _logger;

    public OrderService(IHttpClientFactory httpClientFactory, ILogger<OrderService> logger)
    {
        _httpClient = httpClientFactory.CreateClient("OrderService");
        _logger = logger;
    }

    public async Task<CreateOrderResponse> CreateOrderAsync(CreateOrderRequest request, CancellationToken ct = default)
    {
        try
        {
            var json = JsonSerializer.Serialize(request);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            _logger.LogInformation("Creating order for user {UserId}", request.UserId);
            
            var response = await _httpClient.PostAsync("/orders", content, ct);
            
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync(ct);
                _logger.LogError("Failed to create order: {Error}", error);
                throw new HttpRequestException($"Order service error: {error}");
            }

            var responseBody = await response.Content.ReadAsStringAsync(ct);
            var result = JsonSerializer.Deserialize<CreateOrderResponse>(responseBody) 
                         ?? throw new InvalidOperationException("Failed to deserialize response");
            
            _logger.LogInformation("Order created successfully: {OrderId}", result.OrderId);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating order");
            throw;
        }
    }

    public async Task<OrderStatusResponse> GetOrderStatusAsync(Guid orderId, CancellationToken ct = default)
    {
        try
        {
            _logger.LogInformation("Getting status for order {OrderId}", orderId);
            
            var response = await _httpClient.GetAsync($"/orders/{orderId}", ct);
            
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync(ct);
                _logger.LogError("Failed to get order status: {Error}", error);
                throw new HttpRequestException($"Order service error: {error}");
            }

            var responseBody = await response.Content.ReadAsStringAsync(ct);
            var result = JsonSerializer.Deserialize<OrderStatusResponse>(responseBody) 
                         ?? throw new InvalidOperationException("Failed to deserialize response");
            
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting order status");
            throw;
        }
    }
}

public record CreateOrderRequest(Guid UserId, decimal Amount);
public record CreateOrderResponse(Guid OrderId, string Status);
public record OrderStatusResponse(Guid OrderId, string Status, decimal Amount, DateTime CreatedAt);