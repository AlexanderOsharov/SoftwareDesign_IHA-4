using Microsoft.AspNetCore.SignalR;
using OrderService.Models;
using System.Text.Json;

namespace OrderService.Hubs;

public class OrderStatusHub : Hub
{
    private static readonly Dictionary<Guid, HashSet<string>> _connections = new();

    public async Task SubscribeToOrder(string orderIdStr)
    {
        if (Guid.TryParse(orderIdStr, out var orderId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, orderId.ToString());
            
            lock (_connections)
            {
                if (!_connections.ContainsKey(orderId))
                    _connections[orderId] = new HashSet<string>();
                _connections[orderId].Add(Context.ConnectionId);
            }
            
            await Clients.Caller.SendAsync("Subscribed", new 
            { 
                OrderId = orderId,
                Message = $"Вы успешно подписались на обновления заказа {orderId}"
            });
        }
        else
        {
            await Clients.Caller.SendAsync("SubscriptionError", "Неверный формат ID заказа");
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        lock (_connections)
        {
            var connectionsToRemove = new List<Guid>();
            
            foreach (var (orderId, conns) in _connections)
            {
                conns.Remove(Context.ConnectionId);
                if (conns.Count == 0)
                    connectionsToRemove.Add(orderId);
            }
            
            foreach (var orderId in connectionsToRemove)
                _connections.Remove(orderId);
        }
        
        await base.OnDisconnectedAsync(exception);
    }

    public static async Task NotifyOrderStatusChanged(
        IHubContext<OrderStatusHub> hubContext, 
        Guid orderId, 
        OrderStatus status,
        string? message = null)
    {
        try
        {
            var notification = new
            {
                OrderId = orderId,
                Status = status.ToString(),
                Message = message ?? GetStatusMessage(status),
                Timestamp = DateTime.UtcNow
            };
            
            await hubContext.Clients.Group(orderId.ToString())
                .SendAsync("OrderStatusChanged", JsonSerializer.Serialize(notification));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error sending notification: {ex.Message}");
        }
    }

    private static string GetStatusMessage(OrderStatus status)
    {
        return status switch
        {
            OrderStatus.Created => "Заказ успешно создан",
            OrderStatus.PaymentPending => "Ожидается оплата заказа",
            OrderStatus.PaymentFailed => "Оплата заказа не удалась",
            OrderStatus.Finished => "Заказ успешно оплачен",
            _ => "Статус заказа обновлен"
        };
    }
}