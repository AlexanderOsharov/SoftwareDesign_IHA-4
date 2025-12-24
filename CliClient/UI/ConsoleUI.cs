using System.Text;
using CliClient.Services;
using CliClient.UI;

namespace CliClient.UI;

public static class ConsoleUI
{
    // Цветовые константы
    public const string Green = "\x1b[92m";
    public const string Yellow = "\x1b[93m";
    public const string Cyan = "\x1b[96m";
    public const string Red = "\x1b[91m";
    public const string Reset = "\x1b[0m";
    public const string Blue = "\x1b[94m";
    public const string Magenta = "\x1b[95m";
    public const string Gray = "\x1b[90m";
    
    private static DisplaySettings? _currentSettings;
    
    static ConsoleUI()
    {
        Console.OutputEncoding = Encoding.UTF8;
    }
    
    public static void SetDisplaySettings(DisplaySettings settings)
    {
        _currentSettings = settings;
    }
    
    public static void ShowHeader(string title)
    {
        Console.Clear();
        
        // Применяем настройки цветов
        var headerColor = _currentSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            ColorMode.Simple => Cyan,
            _ => Cyan // Full
        };
        
        var titleLength = GetDisplayLength(title);
        var totalWidth = 58;
        var padding = (totalWidth - titleLength - 2) / 2;
        
        Console.WriteLine($"{headerColor}╔════════════════════════════════════════════════════════╗{Reset}");
        Console.Write($"{headerColor}║{Reset}");
        Console.Write(new string(' ', Math.Max(0, padding)));
        Console.Write($"{title}");
        Console.Write(new string(' ', Math.Max(0, totalWidth - titleLength - padding - 4)));
        Console.WriteLine($"{headerColor}║{Reset}");
        Console.WriteLine($"{headerColor}╚════════════════════════════════════════════════════════╝{Reset}");
    }
    
    private static int GetDisplayLength(string text)
    {
        return text.Length;
    }
    
    public static void ShowMenu(Dictionary<string, string> menuItems, string? subtitle = null)
    {
        if (!string.IsNullOrEmpty(subtitle))
        {
            Console.WriteLine($"\n{subtitle}\n");
        }
        
        var menuColor = _currentSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            ColorMode.Simple => Blue,
            _ => Magenta // Full
        };
        
        foreach (var item in menuItems)
        {
            Console.WriteLine($"{menuColor}{item.Key}.{Reset} {item.Value}");
        }
    }
    
    public static void ShowNotification(Notification notification, DisplaySettings? settings = null)
    {
        var useSettings = settings ?? _currentSettings;
        
        var color = useSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            ColorMode.Simple => GetSimpleColor(notification.Type),
            _ => GetFullColor(notification.Type) // Full
        };
        
        var icon = (useSettings?.ShowEmojis ?? true) 
            ? GetNotificationIcon(notification.Type) 
            : "";
        
        Console.WriteLine($"{color}{icon} {notification.Content}{Reset}");
        Console.WriteLine($"{Gray}⏰ {notification.Timestamp:HH:mm:ss}{Reset}\n");
    }
    
    private static string GetFullColor(NotificationType type)
    {
        return type switch
        {
            NotificationType.Error => Red,
            NotificationType.PaymentSuccess => Green,
            NotificationType.PaymentFailed => Red,
            NotificationType.OrderCreated => Cyan,
            NotificationType.StatusChanged => Blue,
            NotificationType.BalanceUpdated => Green,
            _ => Yellow
        };
    }
    
    private static string GetSimpleColor(NotificationType type)
    {
        return type switch
        {
            NotificationType.Error => Red,
            NotificationType.PaymentSuccess => Green,
            NotificationType.PaymentFailed => Red,
            NotificationType.OrderCreated => Cyan,
            NotificationType.StatusChanged => Blue,
            NotificationType.BalanceUpdated => Green,
            _ => Yellow
        };
    }
    
    private static string GetNotificationIcon(NotificationType type)
    {
        return type switch
        {
            NotificationType.Error => "❌",
            NotificationType.PaymentSuccess => "✅",
            NotificationType.PaymentFailed => "❌",
            NotificationType.OrderCreated => "📦",
            NotificationType.StatusChanged => "🔄",
            NotificationType.BalanceUpdated => "💰",
            _ => "ℹ️"
        };
    }
    
    public static void ShowNotificationHistory(List<Notification> notifications, string title = "История уведомлений", DisplaySettings? settings = null)
    {
        ShowHeader(title);
        
        if (!notifications.Any())
        {
            Console.WriteLine($"{Yellow}ℹ️ Уведомлений нет{Reset}\n");
            return;
        }
        
        Console.WriteLine($"{Yellow}Всего уведомлений: {notifications.Count}{Reset}\n");
        
        foreach (var notification in notifications)
        {
            Console.WriteLine($"{Gray}════════════════════════════════════════════════════════{Reset}");
            ShowNotification(notification, settings);
        }
        
        Console.WriteLine($"{Gray}════════════════════════════════════════════════════════{Reset}");
    }
    
    public static void ShowOrders(List<OrderInfo> orders)
    {
        if (!orders.Any())
        {
            Console.WriteLine($"{Yellow}ℹ️ Заказов нет{Reset}");
            return;
        }
        
        Console.WriteLine($"{Blue}📋 Список заказов ({orders.Count}):{Reset}\n");
        
        foreach (var order in orders)
        {
            var statusColor = GetOrderStatusColor(order.Status);
            
            Console.WriteLine($"{Cyan}📦 Заказ: {order.Id}{Reset}");
            Console.WriteLine($"   💰 Сумма: {order.Amount:F2} ₽");
            Console.WriteLine($"   📊 Статус: {statusColor}{order.Status}{Reset}");
            Console.WriteLine($"   📅 Создан: {order.CreatedAt:dd.MM.yyyy HH:mm:ss}");
            if (order.UpdatedAt.HasValue)
            {
                Console.WriteLine($"   🔄 Обновлен: {order.UpdatedAt.Value:dd.MM.yyyy HH:mm:ss}");
            }
            Console.WriteLine();
        }
    }
    
    private static string GetOrderStatusColor(string status)
    {
        return _currentSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            _ => status.ToLower() switch
            {
                "finished" => Green,
                "paymentfailed" => Red,
                "waitingforfunds" => Yellow,
                "paymentpending" => Blue,
                _ => Cyan
            }
        };
    }

    public static void ShowOrderProgress(string status)
    {
        if (!(_currentSettings?.ShowProgressAnimation ?? true))
        {
            Console.WriteLine($"\n{Blue}📊 Статус: {status}{Reset}\n");
            return;
        }
        
        var animation = new Dictionary<string, string[]>
        {
            ["Created"] = new[] { "🛒 Создан заказ", "🔄 Обрабатывается", "⏳ Ожидает оплаты" },
            ["PaymentPending"] = new[] { "💳 Проверка платежа", "⏳ Ожидание подтверждения", "✅ Оплата принята" },
            ["Finished"] = new[] { "✅ Оплачено", "🚚 Отправляется", "🎉 Заказ выполнен" },
            ["PaymentFailed"] = new[] { "❌ Ошибка оплаты", "🔄 Попытка повтора", "📞 Свяжитесь с поддержкой" }
        };

        if (animation.TryGetValue(status, out var frames))
        {
            Console.WriteLine($"\n{Yellow}📦 Статус заказа:{Reset}");
            foreach (var frame in frames)
            {
                Console.Write($"\r{frame}");
                Thread.Sleep(300);
            }
            Console.WriteLine($"\n{Green}✓ Текущий статус: {status}{Reset}\n");
        }
        else
        {
            Console.WriteLine($"\n{Blue}📊 Статус: {status}{Reset}\n");
        }
    }
    
    public static void ShowError(string message)
    {
        var color = _currentSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            _ => Red
        };
        Console.WriteLine($"{color}❌ {message}{Reset}");
    }
    
    public static void ShowSuccess(string message)
    {
        var color = _currentSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            _ => Green
        };
        Console.WriteLine($"{color}✅ {message}{Reset}");
    }
    
    public static void ShowWarning(string message)
    {
        var color = _currentSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            _ => Yellow
        };
        Console.WriteLine($"{color}⚠️ {message}{Reset}");
    }
    
    public static void ShowInfo(string message)
    {
        var color = _currentSettings?.ColorMode switch
        {
            ColorMode.Monochrome => Reset,
            _ => Blue
        };
        Console.WriteLine($"{color}ℹ️ {message}{Reset}");
    }
    
    public static void WaitForEnter(string message = "Нажмите Enter для продолжения...")
    {
        Console.WriteLine($"\n{Gray}{message}{Reset}");
        Console.ReadLine();
    }
}

public class OrderInfo
{
    public Guid Id { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}