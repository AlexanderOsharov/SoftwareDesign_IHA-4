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
    
    public async Task<bool> SubscribeToOrderAsync(Guid orderId)
    {
        if (_connections.ContainsKey(orderId))
        {
            var connection = _connections[orderId];
            if (connection.State == HubConnectionState.Connected)
            {
                return true; // Уже подписаны
            }
            else
            {
                await connection.DisposeAsync();
                _connections.Remove(orderId);
            }
        }
        
        var conn = new HubConnectionBuilder()
            .WithUrl("http://order-service:80/hubs/orderstatus")
            .WithAutomaticReconnect()
            .Build();
        
        try
        {
            await conn.StartAsync();
            await conn.InvokeAsync("SubscribeToOrder", orderId.ToString());
            
            // Настраиваем обработчик статуса заказа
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
                    
                    bool requiresAction = data.TryGetProperty("requiresAction", out var req) && req.GetBoolean();

                    if (!string.IsNullOrEmpty(orderIdStr) && Guid.TryParse(orderIdStr, out var oidGuid))
                    {
                        var notification = new Notification
                        {
                            Type = status == "WaitingForFunds" ? NotificationType.Info : 
                                   status == "Finished" ? NotificationType.StatusChanged :
                                   NotificationType.Error,
                            Content = $"📦 Заказ {oidGuid}\n📊 Статус: {status}\n📝 {msg}",
                            Timestamp = DateTime.Now,
                            OrderId = orderIdStr
                        };
                        
                        _notificationService.AddNotification(_currentUserId, notification);
                        
                        // Выводим в реальном времени с цветом
                        var color = status == "Finished" ? ConsoleUI.Green : 
                                   status == "WaitingForFunds" ? ConsoleUI.Yellow :
                                   status == "PaymentFailed" ? ConsoleUI.Red : ConsoleUI.Cyan;
                        
                        Console.WriteLine($"\n🔔 {color}{notification.Content}{ConsoleUI.Reset}\n⏰ {notification.Timestamp:HH:mm:ss}\n");
                        if (requiresAction && status == "WaitingForFunds")
                        {
                            Console.WriteLine($"\n{color}💡 Совет: Пополните баланс для автоматической оплаты заказа{color}\x1b[0m");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка обработки уведомления: {ex.Message}");
                }
            });
            
            // ✅ ДОБАВЛЯЕМ: Обработчик уведомлений о платежах
            conn.On<string>("PaymentCompleted", (message) =>
            {
                try
                {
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
                            Content = success 
                                ? $"✅ Платеж успешен!\n📦 Заказ: {orderId}\n💳 Сумма: {amount:F2} ₽\n💰 Новый баланс: {balance:F2} ₽\n📝 {msg}"
                                : $"❌ Платеж отклонен!\n📦 Заказ: {orderId}\n💳 Сумма: {amount:F2} ₽\n💰 Текущий баланс: {balance:F2} ₽\n📝 {msg}",
                            Timestamp = DateTime.Now,
                            OrderId = orderIdStr
                        };
                        
                        _notificationService.AddNotification(_currentUserId, notification);
                        
                        // Выводим в реальном времени
                        var color = success ? ConsoleUI.Green : ConsoleUI.Red;
                        Console.WriteLine($"\n{color}{notification.Content}{ConsoleUI.Reset}\n⏰ {notification.Timestamp:HH:mm:ss}\n");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Ошибка обработки платежного уведомления: {ex.Message}");
                }
            });
            
            _connections[orderId] = conn;
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Ошибка подключения к SignalR: {ex.Message}");
            await conn.DisposeAsync();
            return false;
        }
    }
    
    public void UnsubscribeFromOrder(Guid orderId)
    {
        if (_connections.TryGetValue(orderId, out var connection))
        {
            connection.DisposeAsync();
            _connections.Remove(orderId);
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