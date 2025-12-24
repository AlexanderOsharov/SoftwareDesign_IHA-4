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
        ConsoleUI.SetDisplaySettings(settings); // Устанавливаем настройки для ConsoleUI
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

    private void ShowAsList(List<Notification> notifications)
    {
        ConsoleUI.ShowHeader("📨 Уведомления (список)");
        Console.WriteLine($"{ConsoleUI.Yellow}Всего уведомлений: {notifications.Count}{ConsoleUI.Reset}\n");
        
        foreach (var notification in notifications)
        {
            Console.WriteLine($"{ConsoleUI.Gray}════════════════════════════════════════════════════════{ConsoleUI.Reset}");
            ShowNotification(notification);
        }
        
        Console.WriteLine($"{ConsoleUI.Gray}════════════════════════════════════════════════════════{ConsoleUI.Reset}");
        
        ShowListActions(notifications);
    }

    private void ShowListActions(List<Notification> notifications)
    {
        Console.WriteLine($"\n{ConsoleUI.Gray}[F] Фильтр • [E] Экспорт • [C] Карточки • [Enter] Назад{ConsoleUI.Reset}");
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
            
            Console.WriteLine($"\n{ConsoleUI.Gray}← [A] Предыдущее • [D] Следующее • [Q] Выйти • [E] Экспорт • [F] Фильтр • [L] Список{ConsoleUI.Reset}");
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
        
        Console.WriteLine($"{color}╔════════════════════════════════════════════════════════╗{ConsoleUI.Reset}");
        Console.WriteLine($"{color}║ {icon} {notification.Type,-20} {notification.Timestamp:HH:mm:ss} ║{ConsoleUI.Reset}");
        Console.WriteLine($"{color}╠════════════════════════════════════════════════════════╣{ConsoleUI.Reset}");
        
        var lines = notification.Content.Split('\n');
        foreach (var line in lines)
        {
            if (line.Length > 54)
            {
                // Разбиваем длинные строки
                for (int i = 0; i < line.Length; i += 54)
                {
                    var part = line.Substring(i, Math.Min(54, line.Length - i));
                    Console.WriteLine($"{color}║ {part,-54} ║{ConsoleUI.Reset}");
                }
            }
            else
            {
                Console.WriteLine($"{color}║ {line,-54} ║{ConsoleUI.Reset}");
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
                            Console.WriteLine($"{color}║ 📦 Статус заказа: {statusColor}{statusStr,-38}{color} ║{ConsoleUI.Reset}");
                        }
                    }
                }
                catch { /* Игнорируем ошибки */ }
            }
            
            Console.WriteLine($"{color}║ 📦 ID заказа: {notification.OrderId,-39} ║{ConsoleUI.Reset}");
        }
        
        Console.WriteLine($"{color}╚════════════════════════════════════════════════════════╝{ConsoleUI.Reset}");
    }

    private void ShowNotification(Notification notification)
    {
        var color = GetNotificationColor(notification.Type);
        var icon = _settings.ShowEmojis ? GetNotificationIcon(notification.Type) : "";
        
        if (_settings.ShowEmojis)
        {
            Console.WriteLine($"{color}{icon} {notification.Content}{ConsoleUI.Reset}");
        }
        else
        {
            // Без эмодзи
            var cleanContent = notification.Content
                .Replace("📦", "[Заказ]")
                .Replace("💰", "[Сумма]")
                .Replace("📊", "[Статус]")
                .Replace("✅", "[Успех]")
                .Replace("❌", "[Ошибка]")
                .Replace("⏳", "[Ожидание]")
                .Replace("💳", "[Платеж]")
                .Replace("🔄", "[Обновление]");
                
            Console.WriteLine($"{color}{cleanContent}{ConsoleUI.Reset}");
        }
        
        Console.WriteLine($"{ConsoleUI.Gray}⏰ {notification.Timestamp:HH:mm:ss}{ConsoleUI.Reset}\n");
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
            _ => "ℹ️"
        };
    }

    private string GetStatusColor(string status)
    {
        if (_settings.ColorMode == ColorMode.Monochrome)
            return ConsoleUI.Reset;
            
        return status.ToLower() switch
        {
            "finished" => ConsoleUI.Green,
            "paymentfailed" => ConsoleUI.Red,
            "waitingforfunds" => ConsoleUI.Yellow,
            "paymentpending" => ConsoleUI.Blue,
            _ => ConsoleUI.Cyan
        };
    }

    public void ShowFilteredNotifications()
    {
        ConsoleUI.ShowHeader("Фильтр уведомлений");
        
        var filter = new NotificationFilter();
        
        Console.WriteLine("Тип уведомления:");
        Console.WriteLine("1. Все");
        Console.WriteLine("2. Создание заказа");
        Console.WriteLine("3. Успешный платеж");
        Console.WriteLine("4. Ошибка платежа");
        Console.WriteLine("5. Обновление баланса");
        Console.WriteLine("6. Изменение статуса");
        Console.Write("Выберите тип: ");
        
        var typeChoice = Console.ReadLine();
        filter.Type = typeChoice switch
        {
            "2" => NotificationType.OrderCreated,
            "3" => NotificationType.PaymentSuccess,
            "4" => NotificationType.PaymentFailed,
            "5" => NotificationType.BalanceUpdated,
            "6" => NotificationType.StatusChanged,
            _ => null
        };
        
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
        }
        
        Console.WriteLine("\nСортировка:");
        Console.WriteLine("1. Сначала новые");
        Console.WriteLine("2. Сначала старые");
        Console.WriteLine("3. По типу");
        var sortChoice = Console.ReadLine()?.Trim();
        filter.SortBy = sortChoice switch
        {
            "2" => SortBy.DateAscending,
            "3" => SortBy.Type,
            _ => SortBy.DateDescending
        };
        
        var notifications = _notificationService.GetNotifications(_userId, filter);
        
        if (!notifications.Any())
        {
            ConsoleUI.ShowInfo("ℹ️ Уведомлений не найдено");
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

    private void SaveSettings()
    {
        try
        {
            var settingsService = new DisplaySettingsService();
            settingsService.SaveSettings();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"⚠️ Ошибка сохранения настроек: {ex.Message}");
        }
    }
}