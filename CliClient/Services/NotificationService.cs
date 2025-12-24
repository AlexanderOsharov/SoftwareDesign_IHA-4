using System.Text.Json;

namespace CliClient.Services;

public class NotificationService
{
    private readonly Dictionary<Guid, List<Notification>> _userNotifications = new();
    private readonly object _lock = new();
    
    public void AddNotification(Guid userId, Notification notification)
    {
        lock (_lock)
        {
            if (!_userNotifications.ContainsKey(userId))
            {
                _userNotifications[userId] = new List<Notification>();
            }

            // Улучшенная проверка на дубликаты
            if (!IsDuplicate(_userNotifications[userId], notification))
            {
                _userNotifications[userId].Insert(0, notification);

                if (_userNotifications[userId].Count > 1000)
                {
                    _userNotifications[userId] = _userNotifications[userId]
                        .Take(1000)
                        .ToList();
                }
            }
        }
    }

    private bool IsDuplicate(List<Notification> existing, Notification newNotification)
    {
        // Проверяем по ключевым полям с учетом типа уведомления
        foreach (var n in existing)
        {
            if (n.Type == newNotification.Type &&
                n.OrderId == newNotification.OrderId &&
                Math.Abs((n.Timestamp - newNotification.Timestamp).TotalSeconds) < 5)
            {
                // Для ошибок платежа проверяем сумму
                if (n.Type == NotificationType.PaymentFailed ||
                    n.Type == NotificationType.PaymentCompleted)
                {
                    var amount1 = ExtractAmountFromContent(n.Content);
                    var amount2 = ExtractAmountFromContent(newNotification.Content);

                    if (Math.Abs(amount1 - amount2) < 0.01m)
                        return true;
                }
                else
                {
                    return true;
                }
            }
        }

        return false;
    }
    
    private string GetNotificationKey(Notification notification)
    {
        // Извлекаем ключевые данные для сравнения
        var lines = notification.Content.Split('\n');
        var keyLines = new List<string>();
        
        foreach (var line in lines)
        {
            if (line.Contains("Заказ:") || 
                line.Contains("Сумма:") || 
                line.Contains("Статус:") ||
                line.Contains("Баланс:") ||
                line.Contains("оплач") ||
                line.Contains("списан") ||
                line.Contains("пополн"))
            {
                keyLines.Add(line.ToLower().Trim());
            }
        }
        
        return string.Join("|", keyLines);
    }
    
    public List<Notification> GetNotifications(Guid userId, NotificationFilter? filter = null)
    {
        if (!_userNotifications.ContainsKey(userId))
            return new List<Notification>();
        
        var notifications = _userNotifications[userId];
        
        if (filter != null)
        {
            notifications = ApplyFilter(notifications, filter);
        }
        
        return notifications;
    }

    public bool HasDuplicate(Guid userId, Notification newNotification, TimeSpan timeWindow)
    {
        if (!_userNotifications.ContainsKey(userId))
            return false;

        var existing = _userNotifications[userId];

        return existing.Any(n =>
            n.Type == newNotification.Type &&
            n.OrderId == newNotification.OrderId &&
            (n.Timestamp - newNotification.Timestamp).Duration() < timeWindow &&
            GetNotificationSignature(n) == GetNotificationSignature(newNotification));
    }

    private string GetNotificationSignature(Notification notification)
    {
        // Создаем сигнатуру на основе ключевых полей
        var keyParts = new List<string>
        {
            notification.Type.ToString(),
            notification.OrderId ?? "no-order",
            ExtractAmountFromContent(notification.Content).ToString("F2")
        };

        return string.Join("|", keyParts);
    }

    private decimal ExtractAmountFromContent(string content)
    {
        try
        {
            var lines = content.Split('\n');
            foreach (var line in lines)
            {
                if (line.Contains("Сумма:") || line.Contains("сумма:"))
                {
                    var parts = line.Split(':');
                    if (parts.Length >= 2)
                    {
                        var amountStr = parts[1]
                            .Replace("₽", "")
                            .Replace(" ", "")
                            .Replace(",", ".")
                            .Trim();

                        if (decimal.TryParse(amountStr, out var amount))
                            return amount;
                    }
                }
            }
        }
        catch { }

        return 0;
    }
    
    public void ClearNotifications(Guid userId)
    {
        if (_userNotifications.ContainsKey(userId))
        {
            _userNotifications[userId].Clear();
        }
    }
    
    public void ExportToFile(Guid userId, string filePath, NotificationFilter? filter = null)
    {
        var notifications = GetNotifications(userId, filter);
        
        var exportData = new
        {
            UserId = userId,
            ExportDate = DateTime.Now,
            TotalCount = notifications.Count,
            Notifications = notifications.Select(n => new
            {
                n.Id,
                Type = n.Type.ToString(),
                n.Content,
                Timestamp = n.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"),
                n.OrderId,
                n.UserId
            }).ToList()
        };
        
        var json = JsonSerializer.Serialize(exportData, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        
        try
        {
            // Для Docker контейнера используем абсолютный путь в контейнере
            if (!Path.IsPathRooted(filePath))
            {
                // Если относительный путь, сохраняем в /app/export
                var exportDir = "/app/export";
                Directory.CreateDirectory(exportDir);
                filePath = Path.Combine(exportDir, filePath);
            }
            
            File.WriteAllText(filePath, json);
        }
        catch (Exception ex)
        {
            // Fallback: сохраняем в текущую директорию
            var fallbackPath = $"notifications_{userId}_{DateTime.Now:yyyyMMdd_HHmmss}.json";
            File.WriteAllText(fallbackPath, json);
            throw new Exception($"Не удалось сохранить по пути '{filePath}'. Сохранено в '{fallbackPath}': {ex.Message}");
        }
    }
    
    private List<Notification> ApplyFilter(List<Notification> notifications, NotificationFilter filter)
    {
        var result = notifications.AsEnumerable();
        
        // Фильтр по ID заказа
        if (!string.IsNullOrEmpty(filter.OrderId))
        {
            result = result.Where(n => 
                (n.OrderId != null && n.OrderId.Contains(filter.OrderId, StringComparison.OrdinalIgnoreCase)));
        }
        
        // Фильтр по типу
        if (filter.Type.HasValue)
        {
            result = result.Where(n => n.Type == filter.Type.Value);
        }
        
        // Фильтр по категории
        if (filter.Category.HasValue)
        {
            result = result.Where(n => GetNotificationCategory(n.Type) == filter.Category.Value);
        }
        
        // Фильтр по дате начала
        if (filter.StartDate.HasValue)
        {
            result = result.Where(n => n.Timestamp >= filter.StartDate.Value);
        }
        
        // Фильтр по дате окончания
        if (filter.EndDate.HasValue)
        {
            result = result.Where(n => n.Timestamp <= filter.EndDate.Value);
        }
        
        // Фильтр по поисковому тексту
        if (!string.IsNullOrEmpty(filter.SearchText))
        {
            result = result.Where(n => 
                n.Content.Contains(filter.SearchText, StringComparison.OrdinalIgnoreCase) ||
                (n.OrderId != null && n.OrderId.Contains(filter.SearchText, StringComparison.OrdinalIgnoreCase)));
        }
        
        // Сортировка
        result = filter.SortBy switch
        {
            SortBy.DateAscending => result.OrderBy(n => n.Timestamp),
            SortBy.DateDescending => result.OrderByDescending(n => n.Timestamp),
            SortBy.Type => result.OrderBy(n => n.Type.ToString()),
            SortBy.Category => result.OrderBy(n => GetNotificationCategory(n.Type).ToString()),
            _ => result.OrderByDescending(n => n.Timestamp) // по умолчанию новые сверху
        };
        
        return result.ToList();
    }
    
    private NotificationCategory GetNotificationCategory(NotificationType type)
    {
        return type switch
        {
            // Заказы
            NotificationType.OrderCreated or 
            NotificationType.OrderCompleted => NotificationCategory.Orders,
            
            // Платежи
            NotificationType.PaymentSuccess or 
            NotificationType.PaymentFailed or 
            NotificationType.PaymentProcessing or
            NotificationType.PaymentCompleted => NotificationCategory.Payments,
            
            // Баланс
            NotificationType.BalanceUpdated => NotificationCategory.Balance,
            
            // Статусы
            NotificationType.StatusChanged => NotificationCategory.Status,
            
            // Ошибки
            NotificationType.Error => NotificationCategory.Errors,
            
            _ => NotificationCategory.Other
        };
    }
}

public class Notification
{
    public Guid Id { get; } = Guid.NewGuid();
    public NotificationType Type { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string? OrderId { get; set; }
    public string? UserId { get; set; }
}

public enum NotificationType
{
    OrderCreated,       // Создание заказа
    OrderCompleted,     // Завершение заказа
    PaymentSuccess,     // Успешный платеж
    PaymentFailed,      // Ошибка платежа
    PaymentProcessing,  // Обработка платежа
    PaymentCompleted,   // Платеж завершен
    BalanceUpdated,     // Обновление баланса
    StatusChanged,      // Изменение статуса
    Error               // Ошибка
}

public enum NotificationCategory
{
    Orders,     // Уведомления о заказах
    Payments,   // Уведомления о платежах
    Balance,    // Уведомления о балансе
    Status,     // Уведомления о статусах
    Errors,     // Уведомления об ошибках
    Other       // Другие уведомления
}

public class NotificationFilter
{
    public string? OrderId { get; set; }
    public NotificationType? Type { get; set; }
    public NotificationCategory? Category { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? SearchText { get; set; }
    public SortBy SortBy { get; set; } = SortBy.DateDescending;
}

public enum SortBy
{
    DateAscending,
    DateDescending,
    Type,
    Category
}