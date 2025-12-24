using Microsoft.AspNetCore.SignalR.Client;
using System.Text.Json;
using CliClient.UI;

namespace CliClient.Services;

public class SignalRService : IDisposable
{
    private readonly Dictionary<Guid, HubConnection> _connections = new();
    private readonly NotificationManager _notificationManager;
    private readonly Guid _currentUserId;
    private readonly DisplaySettingsService _displaySettingsService;
    
    public bool PopupNotificationsEnabled { get; set; } = false;
    public bool IsInNotificationMenu { get; set; }
    
    // Настройки уведомлений
    public bool NotifyOrderCreated { get; set; } = true;
    public bool NotifyPaymentProcessing { get; set; } = true;
    public bool NotifyPaymentCompleted { get; set; } = true;
    public bool NotifyOrderCompleted { get; set; } = true;
    public bool NotifyBalanceUpdates { get; set; } = true;
    public bool NotifyErrors { get; set; } = true;
    
    // Для отслеживания дубликатов
    private readonly HashSet<string> _processedMessages = new();
    private readonly object _processingLock = new();
    
    public SignalRService(
        NotificationManager notificationManager, 
        Guid currentUserId, 
        DisplaySettingsService displaySettingsService)
    {
        _notificationManager = notificationManager;
        _currentUserId = currentUserId;
        _displaySettingsService = displaySettingsService;
        
        LoadSettings();
        PopupNotificationsEnabled = false;
    }
    
    private void LoadSettings()
    {
        var settings = _displaySettingsService.Settings;
        NotifyOrderCreated = settings.NotifyOrderCreated;
        NotifyPaymentProcessing = settings.NotifyPaymentProcessing;
        NotifyPaymentCompleted = settings.NotifyPaymentCompleted;
        NotifyOrderCompleted = settings.NotifyOrderCompleted;
        NotifyBalanceUpdates = settings.NotifyBalanceUpdates;
        NotifyErrors = settings.NotifyErrors;
        PopupNotificationsEnabled = settings.ShowPopupNotifications;
    }
    
    public void SaveSettings()
    {
        var settings = _displaySettingsService.Settings;
        settings.NotifyOrderCreated = NotifyOrderCreated;
        settings.NotifyPaymentProcessing = NotifyPaymentProcessing;
        settings.NotifyPaymentCompleted = NotifyPaymentCompleted;
        settings.NotifyOrderCompleted = NotifyOrderCompleted;
        settings.NotifyBalanceUpdates = NotifyBalanceUpdates;
        settings.NotifyErrors = NotifyErrors;
        settings.ShowPopupNotifications = PopupNotificationsEnabled;
        _displaySettingsService.SaveSettings();
    }
    
    public List<Guid> GetActiveSubscriptions()
    {
        return _connections.Keys.ToList();
    }
    
    public async Task<bool> SubscribeToOrderAsync(Guid orderId)
    {
        try
        {
            if (_connections.ContainsKey(orderId))
            {
                var connection = _connections[orderId];
                if (connection.State == HubConnectionState.Connected)
                {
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
            
            conn.On<string>("OrderCreated", (message) => ProcessOrderCreated(message));
            conn.On<string>("OrderStatusChanged", (message) => ProcessOrderStatus(message));
            conn.On<string>("PaymentCompleted", (message) => ProcessPayment(message));
            conn.On<string>("BalanceUpdated", (message) => ProcessBalanceUpdate(message));
            
            _connections[orderId] = conn;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
    
    private void ProcessOrderCreated(string message)
    {
        try
        {
            if (!NotifyOrderCreated) return;
            
            lock (_processingLock)
            {
                if (_processedMessages.Contains(message))
                    return;
                _processedMessages.Add(message);
            }
            
            var data = JsonSerializer.Deserialize<JsonElement>(message);
            string? orderIdStr = GetStringProperty(data, "orderId", "OrderId");
            string? status = GetStringProperty(data, "status", "Status") ?? "Created";
            decimal amount = GetDecimalProperty(data, "amount", "Amount");
            
            if (!string.IsNullOrEmpty(orderIdStr) && Guid.TryParse(orderIdStr, out var orderId))
            {
                var content = $"📦 Заказ создан!\n" +
                             $"📦 Номер: {orderId}\n" +
                             $"💰 Сумма: {amount:F2} ₽\n" +
                             $"📊 Статус: {GetStatusText(status)}";
                
                var notification = new Notification
                {
                    Type = NotificationType.OrderCreated,
                    Content = content,
                    Timestamp = DateTime.Now,
                    OrderId = orderIdStr,
                    UserId = _currentUserId.ToString()
                };
                
                _notificationManager.AddNotification(notification, true);
            }
        }
        catch { }
    }
    
    private void ProcessOrderStatus(string message)
    {
        try
        {
            lock (_processingLock)
            {
                if (_processedMessages.Contains(message))
                    return;
                _processedMessages.Add(message);
            }
            
            var data = JsonSerializer.Deserialize<JsonElement>(message);
            string? orderIdStr = GetStringProperty(data, "orderId", "OrderId");
            string? status = GetStringProperty(data, "status", "Status");
            string? messageText = GetStringProperty(data, "message", "Message");
            decimal amount = GetDecimalProperty(data, "amount", "Amount");
            
            if (!string.IsNullOrEmpty(orderIdStr) && Guid.TryParse(orderIdStr, out var orderId))
            {
                var (notificationType, content, shouldNotify) = 
                    CreateOrderStatusNotification(status, orderId, messageText, amount);
                
                if (!shouldNotify) return;
                
                // Пропускаем PaymentFailed, так как он обрабатывается в ProcessPayment
                if (notificationType == NotificationType.PaymentFailed) 
                    return;
                
                var notification = new Notification
                {
                    Type = notificationType,
                    Content = content,
                    Timestamp = DateTime.Now,
                    OrderId = orderIdStr,
                    UserId = _currentUserId.ToString()
                };
                
                _notificationManager.AddNotification(notification, true);
            }
        }
        catch { }
    }
    
    private (NotificationType, string, bool) CreateOrderStatusNotification(
        string? status, Guid orderId, string? message, decimal amount)
    {
        status = status?.ToLower();
        
        switch (status)
        {
            case "created":
                if (!NotifyOrderCreated) return (NotificationType.OrderCreated, "", false);
                return (NotificationType.OrderCreated,
                    $"📦 Заказ создан!\n" +
                    $"📦 Номер: {orderId}\n" +
                    $"💰 Сумма: {amount:F2} ₽\n" +
                    $"📊 Статус: Создан",
                    true);
                    
            case "paymentpending":
            case "waitingforpayment":
                if (!NotifyPaymentProcessing) return (NotificationType.PaymentProcessing, "", false);
                return (NotificationType.PaymentProcessing,
                    $"⏳ Ожидание оплаты\n" +
                    $"📦 Заказ: {orderId}\n" +
                    $"💰 Сумма: {amount:F2} ₽\n" +
                    $"📊 Требуется подтверждение платежа",
                    true);
                    
            case "waitingforfunds":
            case "processing":
                if (!NotifyPaymentProcessing) return (NotificationType.PaymentProcessing, "", false);
                return (NotificationType.PaymentProcessing,
                    $"⏳ Обработка платежа\n" +
                    $"📦 Заказ: {orderId}\n" +
                    $"💰 Сумма: {amount:F2} ₽\n" +
                    $"📊 Платеж проверяется системой",
                    true);
                    
            case "paid":
            case "paymentcompleted":
                if (!NotifyPaymentCompleted) return (NotificationType.PaymentCompleted, "", false);
                return (NotificationType.PaymentCompleted,
                    $"✅ Платеж подтвержден\n" +
                    $"📦 Заказ: {orderId}\n" +
                    $"💰 Сумма: {amount:F2} ₽\n" +
                    $"📊 Платеж успешно обработан",
                    true);
                    
            case "finished":
            case "completed":
                if (!NotifyOrderCompleted) return (NotificationType.OrderCompleted, "", false);
                return (NotificationType.OrderCompleted,
                    $"🎉 Заказ завершен!\n" +
                    $"📦 Заказ: {orderId}\n" +
                    $"💰 Сумма: {amount:F2} ₽\n" +
                    $"📊 Заказ успешно выполнен",
                    true);
                    
            case "paymentfailed":
            case "failed":
                if (!NotifyErrors) return (NotificationType.PaymentFailed, "", false);
                return (NotificationType.PaymentFailed,
                    $"❌ Ошибка оплаты\n" +
                    $"📦 Заказ: {orderId}\n" +
                    $"💰 Сумма: {amount:F2} ₽\n" +
                    $"📊 {message ?? "Платеж не прошел"}",
                    true);
                    
            case "cancelled":
                if (!NotifyErrors) return (NotificationType.Error, "", false);
                return (NotificationType.Error,
                    $"🚫 Заказ отменен\n" +
                    $"📦 Заказ: {orderId}\n" +
                    $"💰 Сумма: {amount:F2} ₽\n" +
                    $"📊 {message ?? "Заказ был отменен"}",
                    true);
                    
            default:
                return (NotificationType.StatusChanged,
                    $"🔄 Изменение статуса\n" +
                    $"📦 Заказ: {orderId}\n" +
                    $"📊 Новый статус: {GetStatusText(status)}\n" +
                    $"📝 {message ?? "Статус заказа обновлен"}",
                    true);
        }
    }
    
    private void ProcessPayment(string message)
    {
        try
        {
            lock (_processingLock)
            {
                if (_processedMessages.Contains(message))
                    return;
                _processedMessages.Add(message);
            }

            var data = JsonSerializer.Deserialize<JsonElement>(message);
            string? orderIdStr = GetStringProperty(data, "orderId", "OrderId");
            bool success = GetBoolProperty(data, "success", "Success");
            decimal amount = GetDecimalProperty(data, "amount", "Amount");
            decimal balance = GetDecimalProperty(data, "balance", "Balance");
            string? messageText = GetStringProperty(data, "message", "Message");

            if (!string.IsNullOrEmpty(orderIdStr) && Guid.TryParse(orderIdStr, out var orderId))
            {
                if (success)
                {
                    if (!NotifyPaymentCompleted) return;

                    var paymentNotification = new Notification
                    {
                        Type = NotificationType.PaymentSuccess, // ИЗМЕНЕНО: PaymentSuccess вместо PaymentCompleted
                        Content = $"✅ Платеж подтвержден\n" +
                                 $"📦 Заказ: {orderId}\n" +
                                 $"💰 Сумма: {amount:F2} ₽\n" +
                                 $"💳 Баланс после: {balance:F2} ₽\n" +
                                 $"📝 Транзакция успешно выполнена",
                        Timestamp = DateTime.Now,
                        OrderId = orderIdStr,
                        UserId = _currentUserId.ToString()
                    };

                    _notificationManager.AddNotification(paymentNotification, true);

                    // После успешного платежа автоматически создаем уведомление о завершении заказа
                    if (NotifyOrderCompleted)
                    {
                        var orderCompletedNotification = new Notification
                        {
                            Type = NotificationType.OrderCompleted,
                            Content = $"🎉 Заказ завершен!\n" +
                                     $"📦 Заказ: {orderId}\n" +
                                     $"💰 Сумма: {amount:F2} ₽\n" +
                                     $"📊 Заказ успешно выполнен",
                            Timestamp = DateTime.Now.AddSeconds(1),
                            OrderId = orderIdStr,
                            UserId = _currentUserId.ToString()
                        };

                        _notificationManager.AddNotification(orderCompletedNotification, true);
                    }
                }
                else
                {
                    if (!NotifyErrors) return;

                    // Используем PaymentFailed для ошибок платежей
                    var paymentNotification = new Notification
                    {
                        Type = NotificationType.PaymentFailed,
                        Content = $"❌ Ошибка транзакции\n" +
                                 $"📦 Заказ: {orderId}\n" +
                                 $"💳 Сумма: {amount:F2} ₽\n" +
                                 $"💰 Текущий баланс: {balance:F2} ₽\n" +
                                 $"📝 {messageText ?? "Недостаточно средств"}",
                        Timestamp = DateTime.Now,
                        OrderId = orderIdStr,
                        UserId = _currentUserId.ToString()
                    };

                    _notificationManager.AddNotification(paymentNotification, true);
                }
            }
        }
        catch { }
    }
    
    private void ProcessBalanceUpdate(string message)
    {
        try
        {
            if (!NotifyBalanceUpdates) return;
            
            lock (_processingLock)
            {
                if (_processedMessages.Contains(message))
                    return;
                _processedMessages.Add(message);
            }
            
            var data = JsonSerializer.Deserialize<JsonElement>(message);
            decimal amount = GetDecimalProperty(data, "amount", "Amount");
            decimal newBalance = GetDecimalProperty(data, "newBalance", "NewBalance", "balance", "Balance");
            string? messageText = GetStringProperty(data, "message", "Message");
            string? orderIdStr = GetStringProperty(data, "orderId", "OrderId");
            
            string content;
            
            if (amount >= 0)
            {
                content = $"💰 Баланс пополнен!\n" +
                         $"➕ Сумма: {amount:F2} ₽\n" +
                         $"💰 Новый баланс: {newBalance:F2} ₽\n" +
                         $"📝 {messageText ?? "Пополнение успешно"}";
            }
            else
            {
                content = $"💳 Списание средств\n" +
                         $"➖ Сумма: {Math.Abs(amount):F2} ₽\n" +
                         $"💰 Новый баланс: {newBalance:F2} ₽\n" +
                         $"📝 {messageText ?? "Списание выполнено"}";
                
                if (!string.IsNullOrEmpty(orderIdStr))
                {
                    content += $"\n📦 Связанный заказ: {orderIdStr}";
                }
            }
            
            var notification = new Notification
            {
                Type = NotificationType.BalanceUpdated,
                Content = content,
                Timestamp = DateTime.Now,
                OrderId = orderIdStr,
                UserId = _currentUserId.ToString()
            };
            
            _notificationManager.AddNotification(notification, true);
        }
        catch { }
    }
    
    private string GetStatusText(string? status)
    {
        if (string.IsNullOrEmpty(status))
            return "Неизвестно";
            
        return status.ToLower() switch
        {
            "created" => "Создан",
            "paymentpending" or "waitingforpayment" => "Ожидает оплаты",
            "waitingforfunds" or "processing" => "В обработке",
            "paid" or "paymentcompleted" => "Оплачен",
            "finished" or "completed" => "Завершен",
            "paymentfailed" or "failed" => "Ошибка оплаты",
            "cancelled" => "Отменен",
            _ => status
        };
    }
    
    private string? GetStringProperty(JsonElement data, params string[] propertyNames)
    {
        foreach (var propName in propertyNames)
        {
            if (data.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString();
        }
        return null;
    }
    
    private decimal GetDecimalProperty(JsonElement data, params string[] propertyNames)
    {
        foreach (var propName in propertyNames)
        {
            if (data.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.Number)
                return prop.GetDecimal();
        }
        return 0;
    }
    
    private Guid GetGuidProperty(JsonElement data, params string[] propertyNames)
    {
        foreach (var propName in propertyNames)
        {
            if (data.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                if (Guid.TryParse(prop.GetString(), out var guid))
                    return guid;
            }
        }
        return Guid.Empty;
    }
    
    private bool GetBoolProperty(JsonElement data, params string[] propertyNames)
    {
        foreach (var propName in propertyNames)
        {
            if (data.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.True)
                return true;
            if (data.TryGetProperty(propName, out prop) && prop.ValueKind == JsonValueKind.False)
                return false;
        }
        return false;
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
        _processedMessages.Clear();
    }
}