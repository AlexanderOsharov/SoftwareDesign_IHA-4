using Microsoft.AspNetCore.SignalR;
using OrderService.Models;
using System.Text.Json;

namespace OrderService.Hubs;

public class OrderStatusHub : Hub
{
    private readonly ILogger<OrderStatusHub> _logger;

    public OrderStatusHub(ILogger<OrderStatusHub> logger)
    {
        _logger = logger;
    }

    public async Task SubscribeToOrder(string orderIdStr)
    {
        if (Guid.TryParse(orderIdStr, out var orderId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, orderId.ToString());
            
            _logger.LogInformation("👤 Пользователь {ConnectionId} подписался на заказ {OrderId}", 
                Context.ConnectionId, orderId);
            
            await Clients.Caller.SendAsync("Subscribed", new 
            { 
                OrderId = orderId,
                Message = $"Вы успешно подписались на обновления заказа {orderId}",
                Timestamp = DateTime.UtcNow
            });
        }
        else
        {
            await Clients.Caller.SendAsync("SubscriptionError", "Неверный формат ID заказа");
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("👤 Пользователь {ConnectionId} отключился", Context.ConnectionId);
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
            
            var json = JsonSerializer.Serialize(notification);
            
            await hubContext.Clients.Group(orderId.ToString())
                .SendAsync("OrderStatusChanged", json);
                
            Console.WriteLine($"🔔 SignalR: Отправлено уведомление для заказа {orderId}, статус: {status}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ SignalR: Ошибка отправки уведомления: {ex.Message}");
        }
    }

    // 🔥 ДОБАВЛЯЕМ: Метод для отправки платежных уведомлений
    public static async Task NotifyPaymentCompleted(
        IHubContext<OrderStatusHub> hubContext,
        Guid orderId,
        bool success,
        decimal amount,
        decimal balance,
        string? message = null)
    {
        try
        {
            var notification = new
            {
                OrderId = orderId,
                Success = success,
                Amount = amount,
                Balance = balance,
                Message = message ?? (success ? "Платеж успешно завершен" : "Платеж отклонен"),
                Timestamp = DateTime.UtcNow
            };
            
            var json = JsonSerializer.Serialize(notification);
            
            await hubContext.Clients.Group(orderId.ToString())
                .SendAsync("PaymentCompleted", json);
                
            Console.WriteLine($"💰 SignalR: Отправлено платежное уведомление для заказа {orderId}, успех: {success}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ SignalR: Ошибка отправки платежного уведомления: {ex.Message}");
        }
    }

    private static string GetStatusMessage(OrderStatus status)
    {
        return status switch
        {
            OrderStatus.Created => "Заказ успешно создан",
            OrderStatus.PaymentPending => "Ожидается оплата заказа",
            OrderStatus.PaymentFailed => "Оплата заказа не удалась",
            OrderStatus.WaitingForFunds => "Ожидание пополнения баланса",
            OrderStatus.Finished => "Заказ успешно оплачен",
            OrderStatus.Cancelled => "Заказ отменен",
            _ => "Статус заказа обновлен"
        };
    }
}