using CliClient.Services;
using CliClient.UI;
using System.Text.Json;

namespace CliClient;

public class NotificationViewer
{
    private readonly NotificationService _notificationService;
    private readonly Guid _userId;
    private readonly DisplaySettings _settings;
    private readonly ApiService _apiService;

    public NotificationViewer(
        NotificationService notificationService, 
        Guid userId, 
        DisplaySettings settings,
        ApiService apiService)
    {
        _notificationService = notificationService;
        _userId = userId;
        _settings = settings;
        _apiService = apiService;
        ConsoleUI.SetDisplaySettings(settings);
    }

    public void ShowNotifications()
    {
        var notifications = _notificationService.GetNotifications(_userId);
        
        if (!notifications.Any())
        {
            ConsoleUI.ShowInfo("ℹ️ Уведомлений нет");
            ConsoleUI.WaitForEnter();
            return;
        }

        if (_settings.ShowAsCards)
        {
            ShowAsCards(notifications);
        }
        else
        {
            ShowAsList(notifications);
        }
    }

    private void ShowNotification(Notification notification)
    {
        var color = GetNotificationColor(notification.Type);
        var icon = _settings.ShowEmojis ? GetNotificationIcon(notification.Type) : "";
    
        // Применяем настройки эмодзи
        var content = _settings.ShowEmojis 
            ? notification.Content 
            : RemoveEmojis(notification.Content);
    
        Console.WriteLine($"{color}{icon} {content}{ConsoleUI.Reset}");
        Console.WriteLine($"{ConsoleUI.Gray}⏰ {notification.Timestamp:HH:mm:ss}{ConsoleUI.Reset}\n");
    }

    private string RemoveEmojis(string text)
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
            .Replace("🎉", "[Завершено]")
            .Replace("➕", "[Пополнение]")
            .Replace("➖", "[Списание]")
            .Replace("🚫", "[Отменено]");
    }

    private void ShowAsList(List<Notification> notifications)
    {
        ConsoleUI.ShowHeader("📨 Уведомления (список)");
        Console.WriteLine($"{ConsoleUI.Yellow}Всего уведомлений: {notifications.Count}{ConsoleUI.Reset}\n");
        
        foreach (var notification in notifications)
        {
            Console.WriteLine($"{ConsoleUI.Gray}═══════════════════════════════════════════════════════════════{ConsoleUI.Reset}");
            ShowNotification(notification);
        }
        
        Console.WriteLine($"{ConsoleUI.Gray}═══════════════════════════════════════════════════════════════{ConsoleUI.Reset}");
        
        ShowListActions(notifications);
    }

    private void ShowListActions(List<Notification> notifications)
    {
        Console.WriteLine($"\n{ConsoleUI.Gray}[F] Фильтр • [E] Экспорт • [C] Карточки • [S] Статистика • [Enter] Назад{ConsoleUI.Reset}");
        Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
        
        var key = Console.ReadKey(true).Key;
        
        switch (key)
        {
            case ConsoleKey.F:
                ShowFilteredNotifications();
                break;
            case ConsoleKey.E:
                ExportAllNotifications(notifications);
                break;
            case ConsoleKey.C:
                _settings.ShowAsCards = true;
                SaveSettings();
                ShowAsCards(notifications);
                break;
            case ConsoleKey.S:
                ShowNotificationStats(notifications);
                break;
            case ConsoleKey.Enter:
            case ConsoleKey.Escape:
                return;
            default:
                Console.WriteLine("\nℹ️ Нажмите Enter для возврата");
                Console.ReadKey();
                break;
        }
    }

    private void ShowAsCards(List<Notification> notifications)
    {
        int currentIndex = 0;
        
        while (true)
        {
            Console.Clear();
            ConsoleUI.ShowHeader($"📨 Уведомления ({currentIndex + 1}/{notifications.Count})");
            
            var notification = notifications[currentIndex];
            ShowCard(notification);
            
            Console.WriteLine($"\n{ConsoleUI.Gray}← [A] Предыдущее • [D] Следующее • [Q] Выйти • [E] Экспорт • [F] Фильтр • [L] Список • [S] Статус заказа{ConsoleUI.Reset}");
            Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
            
            var key = Console.ReadKey(true).Key;
            
            switch (key)
            {
                case ConsoleKey.A:
                case ConsoleKey.LeftArrow:
                    currentIndex = Math.Max(0, currentIndex - 1);
                    break;
                    
                case ConsoleKey.D:
                case ConsoleKey.RightArrow:
                    currentIndex = Math.Min(notifications.Count - 1, currentIndex + 1);
                    break;
                    
                case ConsoleKey.F:
                    ShowFilteredNotifications();
                    notifications = _notificationService.GetNotifications(_userId);
                    currentIndex = 0;
                    break;
                    
                case ConsoleKey.E:
                    ExportCurrentNotification(notification);
                    break;
                    
                case ConsoleKey.L:
                    _settings.ShowAsCards = false;
                    SaveSettings();
                    ShowAsList(notifications);
                    return;
                    
                case ConsoleKey.S:
                    if (!string.IsNullOrEmpty(notification.OrderId))
                    {
                        ShowOrderStatus(notification.OrderId);
                    }
                    else
                    {
                        Console.WriteLine("\nℹ️ У этого уведомления нет связанного заказа");
                        Thread.Sleep(1500);
                    }
                    break;
                    
                case ConsoleKey.Q:
                case ConsoleKey.Escape:
                    return;
                    
                default:
                    Console.WriteLine("\nℹ️ Используйте A/D для навигации, Q для выхода");
                    Thread.Sleep(1000);
                    break;
            }
        }
    }

    private void ShowCard(Notification notification)
    {
        var color = GetNotificationColor(notification.Type);
        var icon = _settings.ShowEmojis ? GetNotificationIcon(notification.Type) : "";
        
        const int boxWidth = 56;
        
        int GetVisibleLength(string text)
        {
            var clean = System.Text.RegularExpressions.Regex.Replace(
                text, 
                @"\x1b\[[0-9;]*m", 
                "");
            return clean.Length;
        }
        
        // Верхняя рамка
        Console.WriteLine($"{color}╔══════════════════════════════════════════════════════════╗{ConsoleUI.Reset}");
        
        // Заголовок с типом и временем
        var headerText = $"{icon} {GetNotificationTitle(notification.Type)} {notification.Timestamp:HH:mm:ss}";
        var headerVisibleLength = GetVisibleLength(headerText);
        var headerPadding = boxWidth - headerVisibleLength;
        
        Console.WriteLine($"{color}║ {headerText}{new string(' ', Math.Max(0, headerPadding))} ║{ConsoleUI.Reset}");
        Console.WriteLine($"{color}╠══════════════════════════════════════════════════════════╣{ConsoleUI.Reset}");
        
        // Содержимое
        var lines = notification.Content.Split('\n');
        foreach (var line in lines)
        {
            var cleanLine = _settings.ShowEmojis ? line : RemoveEmojis(line);
            var visibleLength = GetVisibleLength(cleanLine);
            
            if (visibleLength > boxWidth)
            {
                // Разбиваем длинные строки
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
        
        if (!string.IsNullOrEmpty(notification.OrderId))
        {
            Console.WriteLine($"{color}║                                                        ║{ConsoleUI.Reset}");
            
            // Пытаемся получить информацию о заказе
            if (Guid.TryParse(notification.OrderId, out var orderId))
            {
                try
                {
                    var response = _apiService.GetAsync<JsonElement>($"/orders/{orderId}").Result;
                    if (response.Success)
                    {
                        var data = response.Data!;
                        if (data.TryGetProperty("status", out var status))
                        {
                            var statusStr = status.GetString()!;
                            var statusColor = GetStatusColor(statusStr);
                            var statusVisibleLength = GetVisibleLength($"📦 Статус заказа: {statusStr}");
                            var statusPadding = boxWidth - statusVisibleLength;
                            Console.WriteLine($"{color}║ 📦 Статус заказа: {statusColor}{statusStr}{color}{new string(' ', Math.Max(0, statusPadding))} ║{ConsoleUI.Reset}");
                        }
                        
                        if (data.TryGetProperty("amount", out var amount))
                        {
                            var amountStr = $"💰 Сумма заказа: {amount.GetDecimal():F2} ₽";
                            var amountVisibleLength = GetVisibleLength(amountStr);
                            var amountPadding = boxWidth - amountVisibleLength;
                            Console.WriteLine($"{color}║ {amountStr}{new string(' ', Math.Max(0, amountPadding))} ║{ConsoleUI.Reset}");
                        }
                    }
                }
                catch { /* Игнорируем ошибки */ }
            }
            
            var orderIdText = $"📦 ID заказа: {notification.OrderId}";
            var orderIdVisibleLength = GetVisibleLength(orderIdText);
            var orderIdPadding = boxWidth - orderIdVisibleLength;
            Console.WriteLine($"{color}║ {orderIdText}{new string(' ', Math.Max(0, orderIdPadding))} ║{ConsoleUI.Reset}");
        }
        
        Console.WriteLine($"{color}╚══════════════════════════════════════════════════════════╝{ConsoleUI.Reset}");
    }

    private string GetNotificationColor(NotificationType type)
    {
        if (_settings.ColorMode == ColorMode.Monochrome)
            return ConsoleUI.Reset;
            
        return type switch
        {
            NotificationType.Error => ConsoleUI.Red,
            NotificationType.PaymentSuccess => ConsoleUI.Green,
            NotificationType.PaymentFailed => ConsoleUI.Red,
            NotificationType.OrderCreated => ConsoleUI.Cyan,
            NotificationType.StatusChanged => ConsoleUI.Blue,
            NotificationType.BalanceUpdated => ConsoleUI.Green,
            NotificationType.PaymentProcessing => ConsoleUI.Yellow,
            NotificationType.OrderCompleted => ConsoleUI.Green,
            _ => ConsoleUI.Yellow
        };
    }

    private string GetNotificationIcon(NotificationType type)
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
            NotificationType.PaymentCompleted => "Платеж подтвержден",
            NotificationType.OrderCompleted => "Заказ завершен",
            _ => "Уведомление"
        };
    }

    private string GetStatusColor(string status)
    {
        if (_settings.ColorMode == ColorMode.Monochrome)
            return ConsoleUI.Reset;
            
        return status.ToLower() switch
        {
            "finished" or "completed" => ConsoleUI.Green,
            "paymentfailed" => ConsoleUI.Red,
            "waitingforfunds" or "paymentpending" or "processing" => ConsoleUI.Yellow,
            "created" => ConsoleUI.Cyan,
            _ => ConsoleUI.Blue
        };
    }

    public void ShowFilteredNotifications()
    {
        ConsoleUI.ShowHeader("Фильтр уведомлений");

        var filter = new NotificationFilter();

        Console.WriteLine("Категория уведомления:");
        Console.WriteLine("1. Все категории");
        Console.WriteLine("2. Заказы (📦)");
        Console.WriteLine("3. Платежи (💳)");
        Console.WriteLine("4. Баланс (💰)");
        Console.WriteLine("5. Статусы (📊)");
        Console.WriteLine("6. Ошибки (❌)");
        Console.Write("Выберите категорию: ");

        var categoryChoice = Console.ReadLine();
        filter.Category = categoryChoice switch
        {
            "2" => NotificationCategory.Orders,
            "3" => NotificationCategory.Payments,
            "4" => NotificationCategory.Balance,
            "5" => NotificationCategory.Status,
            "6" => NotificationCategory.Errors,
            _ => null
        };

        if (filter.Category == null)
        {
            Console.WriteLine("\nТип уведомления:");
            Console.WriteLine("1. Все типы");
            Console.WriteLine("2. Создание заказа (📦)");
            Console.WriteLine("3. Завершение заказа (🎉)");
            Console.WriteLine("4. Успешный платеж (✅)");
            Console.WriteLine("5. Ошибка платежа (❌)");
            Console.WriteLine("6. Обработка платежа (⏳)");
            Console.WriteLine("7. Платеж завершен (✅)");
            Console.WriteLine("8. Обновление баланса (💰)");
            Console.WriteLine("9. Изменение статуса (🔄)");
            Console.WriteLine("10. Ошибка (❌)");
            Console.Write("Выберите тип: ");

            var typeChoice = Console.ReadLine();
            filter.Type = typeChoice switch
            {
                "2" => NotificationType.OrderCreated,
                "3" => NotificationType.OrderCompleted,
                "4" => NotificationType.PaymentSuccess,
                "5" => NotificationType.PaymentFailed,
                "6" => NotificationType.PaymentProcessing,
                "7" => NotificationType.PaymentCompleted,
                "8" => NotificationType.BalanceUpdated,
                "9" => NotificationType.StatusChanged,
                "10" => NotificationType.Error,
                _ => null
            };
        }
        else
        {
            // Если выбрана категория, показываем подкатегории для уточнения
            switch (filter.Category)
            {
                case NotificationCategory.Orders:
                    Console.WriteLine("\nТип уведомления о заказах:");
                    Console.WriteLine("1. Все типы заказов");
                    Console.WriteLine("2. Создание заказа (📦)");
                    Console.WriteLine("3. Завершение заказа (🎉)");
                    Console.Write("Выберите тип: ");

                    var orderTypeChoice = Console.ReadLine();
                    filter.Type = orderTypeChoice switch
                    {
                        "2" => NotificationType.OrderCreated,
                        "3" => NotificationType.OrderCompleted,
                        _ => null
                    };
                    break;

                case NotificationCategory.Payments:
                    Console.WriteLine("\nТип уведомления о платежах:");
                    Console.WriteLine("1. Все типы платежей");
                    Console.WriteLine("2. Успешный платеж (✅)");
                    Console.WriteLine("3. Ошибка платежа (❌)");
                    Console.WriteLine("4. Обработка платежа (⏳)");
                    Console.WriteLine("5. Платеж завершен (✅)");
                    Console.Write("Выберите тип: ");

                    var paymentTypeChoice = Console.ReadLine();
                    filter.Type = paymentTypeChoice switch
                    {
                        "2" => NotificationType.PaymentSuccess,
                        "3" => NotificationType.PaymentFailed,
                        "4" => NotificationType.PaymentProcessing,
                        "5" => NotificationType.PaymentCompleted,
                        _ => null
                    };
                    break;

                case NotificationCategory.Errors:
                    Console.WriteLine("\nТип ошибок:");
                    Console.WriteLine("1. Все ошибки");
                    Console.WriteLine("2. Ошибка платежа (❌)");
                    Console.WriteLine("3. Другие ошибки (❌)");
                    Console.Write("Выберите тип: ");

                    var errorTypeChoice = Console.ReadLine();
                    filter.Type = errorTypeChoice switch
                    {
                        "2" => NotificationType.PaymentFailed,
                        "3" => NotificationType.Error,
                        _ => null
                    };
                    break;
            }
        }

        Console.Write("\nID заказа (Enter - пропустить): ");
        var orderId = Console.ReadLine()?.Trim();
        if (!string.IsNullOrEmpty(orderId)) filter.OrderId = orderId;

        Console.Write("Поиск текста (Enter - пропустить): ");
        var searchText = Console.ReadLine()?.Trim();
        if (!string.IsNullOrEmpty(searchText)) filter.SearchText = searchText;

        Console.WriteLine("\nПериод:");
        Console.WriteLine("1. Все время");
        Console.WriteLine("2. Последний час");
        Console.WriteLine("3. Сегодня");
        Console.WriteLine("4. Последние 24 часа");
        Console.WriteLine("5. Последняя неделя");
        Console.Write("Выберите период: ");

        var periodChoice = Console.ReadLine();
        switch (periodChoice)
        {
            case "2":
                filter.StartDate = DateTime.Now.AddHours(-1);
                break;
            case "3":
                filter.StartDate = DateTime.Today;
                break;
            case "4":
                filter.StartDate = DateTime.Now.AddHours(-24);
                break;
            case "5":
                filter.StartDate = DateTime.Now.AddDays(-7);
                break;
        }

        Console.WriteLine("\nСортировка:");
        Console.WriteLine("1. Сначала новые");
        Console.WriteLine("2. Сначала старые");
        Console.WriteLine("3. По типу");
        Console.WriteLine("4. По категории");
        var sortChoice = Console.ReadLine()?.Trim();
        filter.SortBy = sortChoice switch
        {
            "2" => SortBy.DateAscending,
            "3" => SortBy.Type,
            "4" => SortBy.Category,
            _ => SortBy.DateDescending
        };

        var notifications = _notificationService.GetNotifications(_userId, filter);

        if (!notifications.Any())
        {
            ConsoleUI.ShowInfo($"ℹ️ Уведомлений не найдено по выбранным критериям");
            ConsoleUI.WaitForEnter();
            return;
        }

        ConsoleUI.ShowHeader($"Отфильтрованные уведомления ({notifications.Count})");

        if (_settings.ShowAsCards)
        {
            ShowAsCards(notifications);
        }
        else
        {
            ShowAsList(notifications);
        }
    }

    private void ShowNotificationStats(List<Notification> notifications)
    {
        ConsoleUI.ShowHeader("📊 Статистика уведомлений");
        
        var stats = new Dictionary<NotificationType, int>();
        var categories = new Dictionary<NotificationCategory, int>();
        
        foreach (var notification in notifications)
        {
            // Статистика по типам
            if (!stats.ContainsKey(notification.Type))
                stats[notification.Type] = 0;
            stats[notification.Type]++;
            
            // Статистика по категориям
            var category = GetNotificationCategory(notification.Type);
            if (!categories.ContainsKey(category))
                categories[category] = 0;
            categories[category]++;
        }
        
        Console.WriteLine($"Всего уведомлений: {notifications.Count}");
        Console.WriteLine($"\n📈 По категориям:");
        
        foreach (var category in categories.OrderByDescending(c => c.Value))
        {
            var percentage = (double)category.Value / notifications.Count * 100;
            Console.WriteLine($"   {GetCategoryIcon(category.Key)} {category.Key}: {category.Value} ({percentage:F1}%)");
        }
        
        Console.WriteLine($"\n📊 По типам:");
        
        foreach (var stat in stats.OrderByDescending(s => s.Value))
        {
            var percentage = (double)stat.Value / notifications.Count * 100;
            Console.WriteLine($"   {GetNotificationIcon(stat.Key)} {GetNotificationTitle(stat.Key)}: {stat.Value} ({percentage:F1}%)");
        }
        
        var todayCount = notifications.Count(n => n.Timestamp.Date == DateTime.Today);
        Console.WriteLine($"\n📅 Сегодня: {todayCount} уведомлений");
        
        ConsoleUI.WaitForEnter();
    }
    
    private NotificationCategory GetNotificationCategory(NotificationType type)
    {
        return type switch
        {
            NotificationType.OrderCreated or 
            NotificationType.OrderCompleted => NotificationCategory.Orders,
            
            NotificationType.PaymentSuccess or 
            NotificationType.PaymentFailed or 
            NotificationType.PaymentProcessing => NotificationCategory.Payments,
            
            NotificationType.BalanceUpdated => NotificationCategory.Balance,
            
            NotificationType.StatusChanged => NotificationCategory.Status,
            
            NotificationType.Error => NotificationCategory.Errors,
            
            _ => NotificationCategory.Other
        };
    }
    
    private string GetCategoryIcon(NotificationCategory category)
    {
        return category switch
        {
            NotificationCategory.Orders => "📦",
            NotificationCategory.Payments => "💳",
            NotificationCategory.Balance => "💰",
            NotificationCategory.Status => "📊",
            NotificationCategory.Errors => "❌",
            _ => "ℹ️"
        };
    }

    private void ExportCurrentNotification(Notification notification)
    {
        Console.Write("Введите имя файла (Enter для автоимени): ");
        var fileName = Console.ReadLine()?.Trim();
        
        if (string.IsNullOrEmpty(fileName))
        {
            fileName = $"notification_{notification.Id}_{DateTime.Now:yyyyMMdd_HHmmss}.json";
        }
        else if (!fileName.EndsWith(".json"))
        {
            fileName += ".json";
        }
        
        try
        {
            var exportData = new
            {
                Notification = new
                {
                    notification.Id,
                    Type = notification.Type.ToString(),
                    Category = GetNotificationCategory(notification.Type).ToString(),
                    notification.Content,
                    Timestamp = notification.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"),
                    notification.OrderId,
                    notification.UserId
                },
                ExportDate = DateTime.Now,
                UserId = _userId
            };
            
            var json = JsonSerializer.Serialize(exportData, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            
            var filePath = Path.Combine("/app/export", fileName);
            File.WriteAllText(filePath, json);
            
            ConsoleUI.ShowSuccess($"✅ Уведомление экспортировано в {filePath}");
        }
        catch (Exception ex)
        {
            ConsoleUI.ShowError($"❌ Ошибка экспорта: {ex.Message}");
        }
        
        ConsoleUI.WaitForEnter();
    }

    private void ExportAllNotifications(List<Notification> notifications)
    {
        Console.Write("Введите имя файла (Enter для автоимени): ");
        var fileName = Console.ReadLine()?.Trim();
        
        if (string.IsNullOrEmpty(fileName))
        {
            fileName = $"notifications_{_userId}_{DateTime.Now:yyyyMMdd_HHmmss}.json";
        }
        else if (!fileName.EndsWith(".json"))
        {
            fileName += ".json";
        }
        
        try
        {
            _notificationService.ExportToFile(_userId, fileName);
            ConsoleUI.ShowSuccess($"✅ Уведомления экспортированы");
        }
        catch (Exception ex)
        {
            ConsoleUI.ShowError($"❌ Ошибка экспорта: {ex.Message}");
        }
        
        ConsoleUI.WaitForEnter();
    }
    
    private void ShowOrderStatus(string orderId)
    {
        try
        {
            var response = _apiService.GetAsync<JsonElement>($"/orders/{orderId}").Result;
            if (response.Success)
            {
                var data = response.Data!;
                ConsoleUI.ShowHeader($"📦 Статус заказа {orderId}");
                
                if (data.TryGetProperty("status", out var status))
                {
                    var statusColor = GetStatusColor(status.GetString()!);
                    Console.WriteLine($"📊 Статус: {statusColor}{status.GetString()}{ConsoleUI.Reset}");
                }
                
                if (data.TryGetProperty("amount", out var amount))
                {
                    Console.WriteLine($"💰 Сумма: {amount.GetDecimal():F2} ₽");
                }
                
                if (data.TryGetProperty("createdAt", out var createdAt))
                {
                    Console.WriteLine($"📅 Создан: {DateTime.Parse(createdAt.GetString()!):dd.MM.yyyy HH:mm:ss}");
                }
                
                if (data.TryGetProperty("updatedAt", out var updatedAt) && updatedAt.ValueKind != JsonValueKind.Null)
                {
                    Console.WriteLine($"🔄 Обновлен: {DateTime.Parse(updatedAt.GetString()!):dd.MM.yyyy HH:mm:ss}");
                }
            }
            else
            {
                ConsoleUI.ShowError($"Ошибка получения статуса заказа: {response.Error}");
            }
        }
        catch (Exception ex)
        {
            ConsoleUI.ShowError($"Ошибка: {ex.Message}");
        }
        
        ConsoleUI.WaitForEnter();
    }

    private void SaveSettings()
    {
        try
        {
            var settingsService = DisplaySettingsService.Instance;
            settingsService.SaveSettings();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"⚠️ Ошибка сохранения настроек: {ex.Message}");
        }
    }
}