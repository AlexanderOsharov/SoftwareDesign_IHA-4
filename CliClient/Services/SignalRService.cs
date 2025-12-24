using Microsoft.AspNetCore.SignalR.Client;
using System.Text.Json;
using CliClient.UI;

namespace CliClient.Services;

public class SignalRService : IDisposable
{
    private readonly Dictionary<Guid, HubConnection> _connections = new();
    private readonly NotificationService _notificationService;
    private readonly Guid _currentUserId;
    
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
                    Console.WriteLine($"📨 Получено уведомление о статусе");
                    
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
                            OrderId = orderIdStr
                        };
                        
                        // Добавляем в историю уведомлений
                        //_notificationService.AddNotification(_currentUserId, notification);
                        
                        // Выводим в консоль
                        ShowNotificationInConsole(notification, status);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка обработки уведомления: {ex.Message}");
                }
            });
            
            // Обработчик платежей
            conn.On<string>("PaymentCompleted", (message) =>
            {
                try
                {
                    Console.WriteLine($"💰 Получено платежное уведомление");
                    
                    var data = JsonSerializer.Deserialize<JsonElement>(message);
                    
                    string? orderIdStr = data.TryGetProperty("orderId", out var oid) ? oid.GetString() :
                                        data.TryGetProperty("OrderId", out var Oid) ? Oid.GetString() : null;
                    
                    bool success = data.TryGetProperty("success", out var succ) && succ.GetBoolean();
                    decimal amount = data.TryGetProperty("amount", out var amt) ? amt.GetDecimal() : 0;
                    decimal balance = data.TryGetProperty("balance", out var bal) ? bal.GetDecimal() : 0;
                    string? msg = data.TryGetProperty("message", out var m) ? m.GetString() :
                                 data.TryGetProperty("Message", out var M) ? M.GetString() : "Платеж обработан";
                    
                    if (!string.IsNullOrEmpty(orderIdStr) && Guid.TryParse(orderIdStr, out var orderId))
                    {
                        var notification = new Notification
                        {
                            Type = success ? NotificationType.PaymentSuccess : NotificationType.PaymentFailed,
                            Content = GetPaymentContent(success, orderId, amount, balance, msg),
                            Timestamp = DateTime.Now,
                            OrderId = orderIdStr
                        };
                        
                        // Добавляем в историю уведомлений
                        //_notificationService.AddNotification(_currentUserId, notification);
                        
                        // Выводим в консоль
                        ShowPaymentInConsole(notification, success);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка обработки платежного уведомления: {ex.Message}");
                }
            });
            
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
    
    private string GetStatusContent(string status, Guid orderId, string message)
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
        
        return $"{emoji} Статус заказа {orderId} изменен\n📊 Новый статус: {status ?? "Unknown"}\n📝 {message ?? "Сообщение отсутствует"}";
    }
    
    private string GetPaymentContent(bool success, Guid orderId, decimal amount, decimal balance, string? message)
    {
        return success 
            ? $"✅ Платеж успешен!\n📦 Заказ: {orderId}\n💳 Сумма: {amount:F2} ₽\n💰 Новый баланс: {balance:F2} ₽\n📝 {message ?? "Платеж завершен"}"
            : $"❌ Платеж отклонен!\n📦 Заказ: {orderId}\n💳 Сумма: {amount:F2} ₽\n💰 Текущий баланс: {balance:F2} ₽\n📝 {message ?? "Ошибка платежа"}";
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
    
    private void ShowPaymentInConsole(Notification notification, bool success)
    {
        var color = success ? ConsoleUI.Green : ConsoleUI.Red;
        Console.WriteLine($"\n{color}{notification.Content}{ConsoleUI.Reset}");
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
        Console.WriteLine("🔌 SignalRService отключен");
    }
}