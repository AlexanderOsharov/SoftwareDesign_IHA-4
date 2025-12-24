using Microsoft.AspNetCore.SignalR.Client;
using System.Text.Json;
using CliClient.UI;

namespace CliClient.Services;

public class SignalRService : IDisposable
{
    private readonly Dictionary<Guid, HubConnection> _connections = new();
    private readonly NotificationService _notificationService;
    private readonly Guid _currentUserId;
    private readonly object _lock = new();
    
    public SignalRService(NotificationService notificationService, Guid currentUserId)
    {
        _notificationService = notificationService;
        _currentUserId = currentUserId;
    }
    
    public List<Guid> GetActiveSubscriptions()
    {
        return _connections.Keys.ToList();
    }
    
    public async Task<bool> SubscribeToOrderAsync(Guid orderId)
    {
        try
        {
            Console.WriteLine($"🔔 Подписываюсь на заказ {orderId}");
            
            if (_connections.ContainsKey(orderId))
            {
                var connection = _connections[orderId];
                if (connection.State == HubConnectionState.Connected)
                {
                    Console.WriteLine($"ℹ️ Уже подписаны на заказ {orderId}");
                    return true;
                }
                else
                {
                    await connection.DisposeAsync();
                    _connections.Remove(orderId);
                }
            }
            
            var conn = new HubConnectionBuilder()
                .WithUrl($"http://order-service:80/hubs/orderstatus")
                .WithAutomaticReconnect()
                .Build();
            
            await conn.StartAsync();
            await conn.InvokeAsync("SubscribeToOrder", orderId.ToString());
            
            // Обработчик статуса заказа
            conn.On<string>("OrderStatusChanged", (message) =>
            {
                try
                {
                    var data = JsonSerializer.Deserialize<JsonElement>(message);
                    
                    string? orderIdStr = data.TryGetProperty("orderId", out var oid) ? oid.GetString() :
                                        data.TryGetProperty("OrderId", out var Oid) ? Oid.GetString() : null;
                    
                    string? status = data.TryGetProperty("status", out var stat) ? stat.GetString() :
                                    data.TryGetProperty("Status", out var Stat) ? Stat.GetString() : "Unknown";
                    
                    string? msg = data.TryGetProperty("message", out var m) ? m.GetString() :
                                 data.TryGetProperty("Message", out var M) ? M.GetString() : "Статус обновлен";
                    
                    if (!string.IsNullOrEmpty(orderIdStr) && Guid.TryParse(orderIdStr, out var oidGuid))
                    {
                        var notification = new Notification
                        {
                            Type = GetNotificationType(status),
                            Content = GetStatusContent(status, oidGuid, msg),
                            Timestamp = DateTime.Now,
                            OrderId = orderIdStr,
                            UserId = _currentUserId.ToString()
                        };
                            
                        // ✅ Добавляем в историю уведомлений
                        _notificationService.AddNotification(_currentUserId, notification);
                            
                        // Выводим в консоль
                        ShowNotificationInConsole(notification, status);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка обработки уведомления: {ex.Message}");
                }
            });
            
            // Обработчик платежей - УБИРАЕМ его, чтобы не дублировать с OrderStatusChanged
            // conn.On<string>("PaymentCompleted", (message) => { ... });
            
            _connections[orderId] = conn;
            Console.WriteLine($"✅ Успешно подписались на заказ {orderId}");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Ошибка подключения к SignalR: {ex.Message}");
            return false;
        }
    }
    
    private NotificationType GetNotificationType(string? status)
    {
        return status?.ToLower() switch
        {
            "finished" => NotificationType.PaymentSuccess,
            "paymentfailed" => NotificationType.PaymentFailed,
            "waitingforfunds" => NotificationType.Info,
            "paymentpending" => NotificationType.Info,
            "created" => NotificationType.OrderCreated,
            _ => NotificationType.StatusChanged
        };
    }
    
    private string GetStatusContent(string? status, Guid orderId, string? message)
    {
        var emoji = status?.ToLower() switch
        {
            "finished" => "✅",
            "paymentfailed" => "❌",
            "waitingforfunds" => "⏳",
            "paymentpending" => "💳",
            "created" => "📦",
            _ => "🔄"
        };
        
        var statusText = status?.ToLower() switch
        {
            "finished" => "✅ Оплата успешно завершена",
            "paymentfailed" => "❌ Ошибка оплаты",
            "waitingforfunds" => "⏳ Ожидание оплаты",
            "paymentpending" => "💳 Обработка платежа",
            "created" => "📦 Заказ создан",
            _ => $"📊 Статус изменен: {status}"
        };
        
        return $"{emoji} {statusText}\n📦 Заказ: {orderId}\n📝 {message ?? "Обновление статуса"}";
    }
    
    private void ShowNotificationInConsole(Notification notification, string status)
    {
        var color = status switch
        {
            "Finished" => ConsoleUI.Green,
            "WaitingForFunds" => ConsoleUI.Yellow,
            "PaymentFailed" => ConsoleUI.Red,
            _ => ConsoleUI.Cyan
        };
        
        Console.WriteLine($"\n🔔 {color}{notification.Content}{ConsoleUI.Reset}");
        Console.WriteLine($"{ConsoleUI.Gray}⏰ {notification.Timestamp:HH:mm:ss}{ConsoleUI.Reset}\n");
    }
    
    public void UnsubscribeFromOrder(Guid orderId)
    {
        if (_connections.TryGetValue(orderId, out var connection))
        {
            connection.DisposeAsync();
            _connections.Remove(orderId);
            Console.WriteLine($"🔕 Отписались от заказа {orderId}");
        }
    }
    
    public void Dispose()
    {
        foreach (var connection in _connections.Values)
        {
            connection.DisposeAsync();
        }
        _connections.Clear();
    }
}