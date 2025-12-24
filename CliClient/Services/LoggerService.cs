using CliClient.UI;

namespace CliClient.Services;

public class LoggerService
{
    private readonly NotificationService _notificationService;
    private Guid _currentUserId;
    
    public LoggerService(NotificationService notificationService, Guid currentUserId)
    {
        _notificationService = notificationService;
        _currentUserId = currentUserId;
    }
    
    public void SetUserId(Guid userId)
    {
        _currentUserId = userId;
    }
    
    public void LogInfo(string message, string? orderId = null)
    {
        // Используем StatusChanged вместо Info, так как Info удален
        AddNotification(NotificationType.StatusChanged, message, orderId);
        Console.WriteLine($"{ConsoleUI.Blue}ℹ️ {message}{ConsoleUI.Reset}");
    }
    
    public void LogSuccess(string message, string? orderId = null)
    {
        AddNotification(NotificationType.PaymentSuccess, message, orderId);
        Console.WriteLine($"{ConsoleUI.Green}✅ {message}{ConsoleUI.Reset}");
    }
    
    public void LogError(string message, string? orderId = null)
    {
        AddNotification(NotificationType.Error, message, orderId);
        Console.WriteLine($"{ConsoleUI.Red}❌ {message}{ConsoleUI.Reset}");
    }
    
    public void LogWarning(string message, string? orderId = null)
    {
        AddNotification(NotificationType.StatusChanged, message, orderId);
        Console.WriteLine($"{ConsoleUI.Yellow}⚠️ {message}{ConsoleUI.Reset}");
    }
    
    public void LogMenuSelection(string menuName, string selection)
    {
        var message = $"Выбор в меню '{menuName}': {selection}";
        AddNotification(NotificationType.StatusChanged, message);
    }
    
    public void LogFilterApplied(string filterType, string value)
    {
        var message = $"Применен фильтр '{filterType}': {value}";
        AddNotification(NotificationType.StatusChanged, message);
    }
    
    private void AddNotification(NotificationType type, string message, string? orderId = null)
    {
        _notificationService.AddNotification(_currentUserId, new Notification
        {
            Type = type,
            Content = message,
            Timestamp = DateTime.Now,
            OrderId = orderId,
            UserId = _currentUserId.ToString()
        });
    }
}