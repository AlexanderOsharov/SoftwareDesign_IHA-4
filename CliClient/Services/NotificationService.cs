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
            
            // Проверяем, нет ли дубликатов (по ID или содержанию)
            var existing = _userNotifications[userId]
                .FirstOrDefault(n => 
                    n.Id == notification.Id || 
                    (n.Content == notification.Content && 
                     n.Timestamp.ToString("yyyyMMddHHmm") == notification.Timestamp.ToString("yyyyMMddHHmm")));
            
            if (existing == null)
            {
                _userNotifications[userId].Add(notification);
                
                // Ограничиваем историю 1000 уведомлений
                if (_userNotifications[userId].Count > 1000)
                {
                    _userNotifications[userId] = _userNotifications[userId]
                        .TakeLast(1000)
                        .ToList();
                }
            }
        }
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
        
        if (!string.IsNullOrEmpty(filter.OrderId))
        {
            result = result.Where(n => 
                (n.OrderId != null && n.OrderId.Contains(filter.OrderId)) ||
                n.Content.Contains(filter.OrderId));
        }
        
        if (filter.Type.HasValue)
        {
            result = result.Where(n => n.Type == filter.Type.Value);
        }
        
        if (filter.StartDate.HasValue)
        {
            result = result.Where(n => n.Timestamp >= filter.StartDate.Value);
        }
        
        if (filter.EndDate.HasValue)
        {
            result = result.Where(n => n.Timestamp <= filter.EndDate.Value);
        }
        
        if (!string.IsNullOrEmpty(filter.SearchText))
        {
            result = result.Where(n => n.Content.Contains(filter.SearchText, StringComparison.OrdinalIgnoreCase));
        }
        
        // Сортировка
        result = filter.SortBy switch
        {
            SortBy.DateAscending => result.OrderBy(n => n.Timestamp),
            SortBy.DateDescending => result.OrderByDescending(n => n.Timestamp),
            SortBy.Type => result.OrderBy(n => n.Type.ToString()),
            _ => result.OrderByDescending(n => n.Timestamp) // по умолчанию новые сверху
        };
        
        return result.ToList();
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
    OrderCreated,
    PaymentSuccess,
    PaymentFailed,
    BalanceUpdated,
    StatusChanged,
    Error,
    Info
}

public class NotificationFilter
{
    public string? OrderId { get; set; }
    public NotificationType? Type { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? SearchText { get; set; }
    public SortBy SortBy { get; set; } = SortBy.DateDescending;
}

public enum SortBy
{
    DateAscending,
    DateDescending,
    Type
}