using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace ApiGateway.Endpoints;

public static class OrderDashboard
{
    public static void MapOrderDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/dashboard/orders/status", async (IHttpClientFactory httpClientFactory) =>
        {
            try
            {
                var httpClient = httpClientFactory.CreateClient("OrderService");
                var response = await httpClient.GetAsync("/orders/dashboard");
                
                if (!response.IsSuccessStatusCode)
                    return Results.Problem("Failed to get dashboard data");
                
                var content = await response.Content.ReadAsStringAsync();
                var data = JsonDocument.Parse(content);
                
                return Results.Ok(new
                {
                    timestamp = DateTime.UtcNow,
                    data = data,
                    visualization = GenerateVisualization(data)
                });
            }
            catch (Exception ex)
            {
                return Results.Problem(ex.Message);
            }
        });
    }

    private static object GenerateVisualization(JsonDocument data)
    {
        // Простая визуализация статусов
        var orders = data.RootElement.EnumerateArray().ToList();
        
        var statusCounts = orders
            .GroupBy(o => o.GetProperty("status").GetString())
            .ToDictionary(g => g.Key!, g => g.Count());
        
        return new
        {
            totalOrders = orders.Count,
            byStatus = statusCounts,
            chart = new
            {
                type = "pie",
                data = statusCounts.Select(kv => new { status = kv.Key, count = kv.Value })
            }
        };
    }
}