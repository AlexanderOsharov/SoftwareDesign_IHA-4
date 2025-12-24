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
            NotificationType.PaymentProcessing => "⏳",
            NotificationType.PaymentCompleted => "✅",
            NotificationType.OrderCompleted => "🎉",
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

    public static string CreateBox(string title, string content, string borderColor = Cyan)
    {
        const int boxWidth = 56;

        // Функция для подсчета видимой длины
        int GetVisibleLength(string text)
        {
            var clean = System.Text.RegularExpressions.Regex.Replace(
                text,
                @"\x1b\[[0-9;]*m",
                "");
            return clean.Length;
        }

        var result = new StringBuilder();

        // Верхняя рамка
        result.AppendLine($"{borderColor}╔══════════════════════════════════════════════════════════╗{Reset}");

        // Заголовок
        if (!string.IsNullOrEmpty(title))
        {
            var titleVisibleLength = GetVisibleLength(title);
            var titlePadding = boxWidth - titleVisibleLength;
            var paddingLeft = titlePadding / 2;
            var paddingRight = titlePadding - paddingLeft;

            result.Append($"{borderColor}║{Reset}");
            result.Append(new string(' ', Math.Max(0, paddingLeft)));
            result.Append($"{title}");
            result.Append(new string(' ', Math.Max(0, paddingRight)));
            result.AppendLine($"{borderColor}║{Reset}");
            result.AppendLine($"{borderColor}╠══════════════════════════════════════════════════════════╣{Reset}");
        }

        // Содержимое
        var lines = content.Split('\n');
        foreach (var line in lines)
        {
            var visibleLength = GetVisibleLength(line);
            var padding = boxWidth - visibleLength;
            result.Append($"{borderColor}║{Reset} ");
            result.Append($"{line}");
            result.Append(new string(' ', Math.Max(0, padding)));
            result.AppendLine($" {borderColor}║{Reset}");
        }

        // Нижняя рамка
        result.Append($"{borderColor}╚══════════════════════════════════════════════════════════╝{Reset}");

        return result.ToString();
    }

    public static void ClearRestOfScreen()
    {
        // Получаем текущую позицию курсора
        int currentLine = Console.CursorTop;

        // Перемещаем курсор в начало следующей строки
        Console.SetCursorPosition(0, currentLine + 1);

        // Очищаем оставшуюся часть экрана
        Console.Write(new string(' ', Console.WindowWidth * (Console.WindowHeight - currentLine - 2)));

        // Возвращаем курсор на исходную позицию
        Console.SetCursorPosition(0, currentLine);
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

public class PopupNotificationViewer
{
    private readonly Notification _notification;
    private readonly DisplaySettings _settings;
    private readonly ApiService? _apiService;
    private readonly int _totalCount;
    private readonly int _currentIndex;
    
    public PopupNotificationViewer(
        Notification notification, 
        DisplaySettings settings, 
        ApiService? apiService,
        int totalCount,
        int currentIndex)
    {
        _notification = notification;
        _settings = settings;
        _apiService = apiService;
        _totalCount = totalCount;
        _currentIndex = currentIndex;
    }
    
    public async Task<bool> ShowAsync()
    {
        Console.Clear();

        // Заголовок с информацией о количестве
        var headerText = $"📨 Новое уведомление ({_currentIndex + 1}/{_totalCount})";
        ConsoleUI.ShowHeader(headerText);

        // Показываем карточку уведомления
        ShowNotificationCard();

        // Навигация
        var navigationInfo = GetNavigationInfo();
        Console.WriteLine($"\n{navigationInfo}{ConsoleUI.Gray}[A] Назад • [D] Вперед • [V] Все уведомления • [Q] Закрыть{ConsoleUI.Reset}");
        Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");

        var key = Console.ReadKey(true);

        switch (key.Key)
        {
            case ConsoleKey.V:
                Console.Clear();
                Console.WriteLine($"{ConsoleUI.Yellow}Перейдите в меню уведомлений (пункт 7){ConsoleUI.Reset}");
                await Task.Delay(1500);
                return false; // Выходим из просмотра

            case ConsoleKey.A:
            case ConsoleKey.LeftArrow:
                if (_currentIndex > 0)
                {
                    Console.WriteLine($"\n{ConsoleUI.Yellow}⬅️ Возврат к предыдущему{ConsoleUI.Reset}");
                    await Task.Delay(300);
                    return true; // Идем назад
                }
                else
                {
                    Console.WriteLine($"\n{ConsoleUI.Yellow}ℹ️ Это первое уведомление{ConsoleUI.Reset}");
                    await Task.Delay(1500);
                    return false; // Остаемся
                }

            case ConsoleKey.D:
            case ConsoleKey.RightArrow:
                if (_currentIndex < _totalCount - 1)
                {
                    Console.WriteLine($"\n{ConsoleUI.Yellow}➡️ Далее ({_totalCount - _currentIndex - 1} осталось){ConsoleUI.Reset}");
                    await Task.Delay(300);
                    return true; // Идем вперед
                }
                else
                {
                    Console.WriteLine($"\n{ConsoleUI.Yellow}ℹ️ Это последнее уведомление{ConsoleUI.Reset}");
                    await Task.Delay(1500);
                    return false; // Остаемся
                }

            case ConsoleKey.Q:
            case ConsoleKey.Enter:
            case ConsoleKey.Escape:
                Console.WriteLine($"\n{ConsoleUI.Yellow}Закрыто{ConsoleUI.Reset}");
                await Task.Delay(300);
                return false; // Выходим

            default:
                // Если нажата другая клавиша - просто закрываем
                Console.WriteLine($"\n{ConsoleUI.Yellow}ℹ️ Закрыто{ConsoleUI.Reset}");
                await Task.Delay(300);
                return false;
        }
    }
    
    private string GetNavigationInfo()
    {
        var info = new StringBuilder();
        
        // Информация о просмотре
        if (_totalCount > 1)
        {
            var progress = $"{ConsoleUI.Cyan}📄 Просмотрено: {_currentIndex + 1} из {_totalCount}{ConsoleUI.Reset}";
            info.AppendLine(progress);
        }
        
        // Информация о количестве уведомлений
        var countInfo = $"{ConsoleUI.Yellow}📬 Всего непрочитанных: {_totalCount}{ConsoleUI.Reset}";
        info.AppendLine(countInfo);
        
        return info.ToString();
    }
    
    private void ShowNotificationCard()
    {
        var color = GetNotificationColor(_notification.Type);
        var icon = _settings.ShowEmojis ? GetNotificationIcon(_notification.Type) : "";
        
        const int boxWidth = 56;
        
        int GetVisibleLength(string text)
        {
            var clean = System.Text.RegularExpressions.Regex.Replace(
                text, 
                @"\x1b\[[0-9;]*m", 
                "");
            return clean.Length;
        }
        
        string RemoveEmojis(string text)
        {
            return text
                .Replace("✅", "[Успех]")
                .Replace("❌", "[Ошибка]")
                .Replace("📦", "[Заказ]")
                .Replace("💰", "[Сумма]")
                .Replace("📊", "[Статус]")
                .Replace("⏳", "[Ожидание]")
                .Replace("💳", "[Платеж]")
                .Replace("🔄", "[Обновление]")
                .Replace("🔔", "[Уведомление]")
                .Replace("👤", "[Пользователь]")
                .Replace("⚠️", "[Внимание]")
                .Replace("ℹ️", "[Инфо]")
                .Replace("➕", "[Пополнение]")
                .Replace("➖", "[Списание]")
                .Replace("🎉", "[Завершено]")
                .Replace("🚫", "[Отменено]");
        }
        
        // Верхняя рамка
        Console.WriteLine($"{color}╔══════════════════════════════════════════════════════════╗{ConsoleUI.Reset}");
        
        // Заголовок с типом и временем
        var headerText = $"{icon} {GetNotificationTitle(_notification.Type)} {_notification.Timestamp:HH:mm:ss}";
        var headerVisibleLength = GetVisibleLength(headerText);
        var headerPadding = boxWidth - headerVisibleLength;
        
        Console.WriteLine($"{color}║ {headerText}{new string(' ', Math.Max(0, headerPadding))} ║{ConsoleUI.Reset}");
        Console.WriteLine($"{color}╠══════════════════════════════════════════════════════════╣{ConsoleUI.Reset}");
        
        // Содержимое
        var lines = _notification.Content.Split('\n');
        foreach (var line in lines)
        {
            var cleanLine = _settings.ShowEmojis ? line : RemoveEmojis(line);
            var visibleLength = GetVisibleLength(cleanLine);
            
            if (visibleLength > boxWidth)
            {
                for (int i = 0; i < cleanLine.Length; i += boxWidth)
                {
                    var part = cleanLine.Substring(i, Math.Min(boxWidth, cleanLine.Length - i));
                    var partVisibleLength = GetVisibleLength(part);
                    var partPadding = boxWidth - partVisibleLength;
                    Console.WriteLine($"{color}║ {part}{new string(' ', Math.Max(0, partPadding))} ║{ConsoleUI.Reset}");
                }
            }
            else
            {
                var padding = boxWidth - visibleLength;
                Console.WriteLine($"{color}║ {cleanLine}{new string(' ', Math.Max(0, padding))} ║{ConsoleUI.Reset}");
            }
        }
        
        // Нижняя рамка
        Console.WriteLine($"{color}╚══════════════════════════════════════════════════════════╝{ConsoleUI.Reset}");
    }
    
    private string GetNotificationColor(NotificationType type)
    {
        if (_settings.ColorMode == ColorMode.Monochrome)
            return ConsoleUI.Reset;
            
        return type switch
        {
            NotificationType.Error => ConsoleUI.Red,
            NotificationType.PaymentSuccess or 
            NotificationType.PaymentCompleted or 
            NotificationType.OrderCompleted => ConsoleUI.Green,
            NotificationType.PaymentFailed => ConsoleUI.Red,
            NotificationType.OrderCreated => ConsoleUI.Cyan,
            NotificationType.StatusChanged => ConsoleUI.Blue,
            NotificationType.BalanceUpdated => ConsoleUI.Green,
            NotificationType.PaymentProcessing => ConsoleUI.Yellow,
            _ => ConsoleUI.Yellow
        };
    }
    
    private string GetNotificationIcon(NotificationType type)
    {
        return type switch
        {
            NotificationType.Error => "❌",
            NotificationType.PaymentSuccess or 
            NotificationType.PaymentCompleted => "✅",
            NotificationType.PaymentFailed => "❌",
            NotificationType.OrderCreated => "📦",
            NotificationType.StatusChanged => "🔄",
            NotificationType.BalanceUpdated => "💰",
            NotificationType.PaymentProcessing => "⏳",
            NotificationType.OrderCompleted => "🎉",
            _ => "ℹ️"
        };
    }
    
    private string GetNotificationTitle(NotificationType type)
    {
        return type switch
        {
            NotificationType.Error => "Ошибка",
            NotificationType.PaymentSuccess => "Успешный платеж",
            NotificationType.PaymentFailed => "Ошибка платежа",
            NotificationType.OrderCreated => "Создание заказа",
            NotificationType.StatusChanged => "Изменение статуса",
            NotificationType.BalanceUpdated => "Обновление баланса",
            NotificationType.PaymentProcessing => "Обработка платежа",
            NotificationType.PaymentCompleted => "Платеж завершен",
            NotificationType.OrderCompleted => "Заказ завершен",
            _ => "Уведомление"
        };
    }
}