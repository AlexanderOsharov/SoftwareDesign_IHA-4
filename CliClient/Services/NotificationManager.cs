using System.Text;
using CliClient.UI;
using CliClient.Models;
using System.Text.Json;

namespace CliClient.Services;

public class NotificationManager
{
    private readonly NotificationService _notificationService;
    private readonly DisplaySettings _settings;
    private readonly Guid _currentUserId;
    private readonly ApiService? _apiService;
    
    // Текущий контекст приложения
    public ApplicationContext CurrentContext { get; private set; } = ApplicationContext.MainMenu;
    
    // Для всплывающих уведомлений
    private readonly List<Notification> _notificationQueue = new();
    private bool _isShowingPopup = false;
    private readonly object _lock = new();
    
    public NotificationManager(
        NotificationService notificationService,
        DisplaySettings settings,
        Guid currentUserId,
        ApiService? apiService = null)
    {
        _notificationService = notificationService;
        _settings = settings;
        _currentUserId = currentUserId;
        _apiService = apiService;
    }
    
    public void SetContext(ApplicationContext context)
    {
        CurrentContext = context;
    }
    
    // Основной метод для добавления уведомления
    public void AddNotification(Notification notification, bool isFromSignalR = false)
    {
        lock (_lock)
        {
            // Добавляем в общий список
            _notificationService.AddNotification(_currentUserId, notification);

            // Если включены всплывающие уведомления и мы не в режиме просмотра уведомлений
            if (_settings.ShowPopupNotifications && 
                CurrentContext != ApplicationContext.NotificationViewer &&
                !_isShowingPopup)
            {
                // Добавляем в очередь
                _notificationQueue.Add(notification);
            }
        }
    }
    
    // Метод для показа всех ожидающих всплывающих уведомлений
    public async Task ShowAllPendingPopupsAsync()
    {
        // Если уже показываем или очередь пуста - выходим
        if (_isShowingPopup || !_notificationQueue.Any())
            return;
        
        lock (_lock)
        {
            if (_isShowingPopup || !_notificationQueue.Any())
                return;
            
            _isShowingPopup = true;
        }
        
        try
        {
            // Сохраняем текущий контекст
            var savedContext = CurrentContext;
            SetContext(ApplicationContext.NotificationPopup);
            
            // Показываем уведомления
            await ShowPopupNotificationsInternal();
            
            // Восстанавливаем контекст
            SetContext(savedContext);
        }
        finally
        {
            lock (_lock)
            {
                _isShowingPopup = false;
            }
        }
    }
    
    private async Task ShowPopupNotificationsInternal()
    {
        int currentIndex = 0;
        
        while (currentIndex < _notificationQueue.Count)
        {
            var notification = _notificationQueue[currentIndex];
            
            // Показываем уведомление
            var shouldContinue = await ShowSinglePopupAsync(notification, currentIndex + 1, _notificationQueue.Count);
            
            if (!shouldContinue)
            {
                // Если пользователь закрыл уведомление - удаляем его из очереди
                lock (_lock)
                {
                    _notificationQueue.RemoveAt(currentIndex);
                }
                // Не увеличиваем индекс, так как следующий элемент сдвинулся на позицию currentIndex
            }
            else
            {
                // Если пользователь хочет продолжить - переходим к следующему
                currentIndex++;
            }
        }
    }
    
    private async Task<bool> ShowSinglePopupAsync(Notification notification, int currentNumber, int totalCount)
    {
        Console.Clear();
        
        // Заголовок
        var headerText = $"📨 Новое уведомление ({currentNumber}/{totalCount})";
        ConsoleUI.ShowHeader(headerText);
        
        // Показываем карточку уведомления
        ShowNotificationCard(notification);
        
        // Навигация
        Console.WriteLine($"\n{ConsoleUI.Gray}← [A] Предыдущее • [D] Следующее • [V] Все уведомления • [Q] Закрыть{ConsoleUI.Reset}");
        Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
        
        var key = Console.ReadKey(true);
        
        switch (key.Key)
        {
            case ConsoleKey.V:
                Console.Clear();
                Console.WriteLine($"{ConsoleUI.Yellow}Для просмотра всех уведомлений выберите пункт 7 в главном меню{ConsoleUI.Reset}");
                await Task.Delay(1500);
                return false;
                
            case ConsoleKey.A:
            case ConsoleKey.LeftArrow:
                if (currentNumber > 1)
                {
                    Console.WriteLine($"\n{ConsoleUI.Yellow}⬅️ Возврат к предыдущему{ConsoleUI.Reset}");
                    await Task.Delay(300);
                    return true; // false = удалить текущее, true = оставить
                }
                else
                {
                    Console.WriteLine($"\n{ConsoleUI.Yellow}ℹ️ Это первое уведомление{ConsoleUI.Reset}");
                    await Task.Delay(1000);
                    return false;
                }
                
            case ConsoleKey.D:
            case ConsoleKey.RightArrow:
                Console.WriteLine($"\n{ConsoleUI.Yellow}➡️ Далее{ConsoleUI.Reset}");
                await Task.Delay(300);
                return false;
                
            case ConsoleKey.Q:
            case ConsoleKey.Enter:
            case ConsoleKey.Escape:
                Console.WriteLine($"\n{ConsoleUI.Yellow}Закрыто{ConsoleUI.Reset}");
                await Task.Delay(300);
                return false;
                
            default:
                // Любая другая клавиша - закрываем
                Console.WriteLine($"\n{ConsoleUI.Yellow}ℹ️ Закрыто{ConsoleUI.Reset}");
                await Task.Delay(300);
                return false;
        }
    }
    
    private void ShowNotificationCard(Notification notification)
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
    
    // Метод для очистки очереди
    public void ClearPendingPopups()
    {
        lock (_lock)
        {
            _notificationQueue.Clear();
        }
    }
    
    // Получить все ожидающие уведомления
    public List<Notification> GetPendingNotifications()
    {
        lock (_lock)
        {
            return new List<Notification>(_notificationQueue);
        }
    }
}