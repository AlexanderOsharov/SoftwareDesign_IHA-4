using CliClient;
using CliClient.Services;
using CliClient.Models;
using CliClient.UI;
using System.Text.Json;

// Инициализация сервисов
var apiService = new ApiService("http://api-gateway:80");
var notificationService = new NotificationService();
var inputService = new InputService();

// Текущий пользователь
Guid currentUserId = Guid.NewGuid();

// Загружаем настройки
var settingsService = DisplaySettingsService.Instance;
var settings = settingsService.Settings;

// Создаём NotificationManager (главный координатор уведомлений)
var notificationManager = new NotificationManager(
    notificationService,
    settings,
    currentUserId,
    apiService);

// Создаём SignalRService
var signalRService = new SignalRService(notificationManager, currentUserId, settingsService);

// Применяем настройки
signalRService.PopupNotificationsEnabled = settings.ShowPopupNotifications;

/*
// Загружаем настройки уведомлений SignalR из DisplaySettings
signalRService.NotifyOrderCreated = settings.NotifyOrderCreated;
signalRService.NotifyPaymentProcessing = settings.NotifyPaymentProcessing;
signalRService.NotifyPaymentCompleted = settings.NotifyPaymentCompleted;
signalRService.NotifyOrderCompleted = settings.NotifyOrderCompleted;
signalRService.NotifyBalanceUpdates = settings.NotifyBalanceUpdates;
signalRService.NotifyErrors = settings.NotifyErrors;
signalRService.PopupNotificationsEnabled = settings.ShowPopupNotifications;
*/

try
{
    await MainLoop();
}
finally
{
    signalRService.Dispose();
}

async Task MainLoop()
{
    while (true)
    {
        try
        {
            notificationManager.SetContext(ApplicationContext.MainMenu);
            ShowMainMenu();
            var choice = Console.ReadLine()?.Trim();
            
            switch (choice)
            {
                case "1": 
                    notificationManager.SetContext(ApplicationContext.CreateOrder);
                    await CreateOrder(); 
                    break;
                case "2": 
                    notificationManager.SetContext(ApplicationContext.TopUpBalance);
                    await TopUpBalance(); 
                    break;
                case "3": 
                    notificationManager.SetContext(ApplicationContext.ViewBalance);
                    await ViewBalance(); 
                    break;
                case "4": 
                    notificationManager.SetContext(ApplicationContext.ListOrders);
                    await ListOrders(); 
                    break;
                case "5": 
                    notificationManager.SetContext(ApplicationContext.ViewOrderStatus);
                    await ViewOrderStatus(); 
                    break;
                case "6": 
                    notificationManager.SetContext(ApplicationContext.ManageSubscriptions);
                    await ManageSubscriptions(); 
                    break;
                case "7": 
                    notificationManager.SetContext(ApplicationContext.NotificationViewer);
                    ShowNotificationsMenu(); 
                    break;
                case "8": 
                    notificationManager.SetContext(ApplicationContext.ChangeUser);
                    ChangeUser(); 
                    break;
                case "9": 
                    notificationManager.SetContext(ApplicationContext.ExportData);
                    ExportDataMenu(); 
                    break;
                case "0": 
                    Console.Clear();
                    Console.WriteLine("👋 До свидания!");
                    return;
                default: 
                    ConsoleUI.ShowWarning("Неверный выбор");
                    ConsoleUI.WaitForEnter();
                    break;
            }
            
            await notificationManager.ShowAllPendingPopupsAsync();
            
            // После каждого действия проверяем статусы заказов
            await CheckPendingOrderStatuses();
        }
        catch (Exception ex)
        {
            Console.Clear();
            ConsoleUI.ShowError($"Критическая ошибка: {ex.Message}");
            ConsoleUI.WaitForEnter();
        }
    }
}

async Task CheckPendingOrderStatuses()
{
    try
    {
        var activeSubscriptions = signalRService.GetActiveSubscriptions();
        foreach (var orderId in activeSubscriptions)
        {
            await CheckAndNotifyOrderStatus(orderId);
        }
    }
    catch { }
}

async Task CheckAndNotifyOrderStatus(Guid orderId)
{
    try
    {
        var response = await apiService.GetAsync<JsonElement>($"/orders/{orderId}");
        
        if (response.Success)
        {
            var data = response.Data!;
            if (data.TryGetProperty("status", out var statusElement))
            {
                var status = statusElement.GetString()!;
                var statusText = GetStatusText(status);
                
                // Проверяем, не уведомляли ли уже об этом статусе
                var existingNotifications = notificationService.GetNotifications(currentUserId);
                var alreadyNotified = existingNotifications.Any(n => 
                    n.OrderId == orderId.ToString() && 
                    n.Content.Contains($"Статус: {statusText}"));
                
                if (!alreadyNotified && 
                    (status.ToLower() == "finished" || status.ToLower() == "completed"))
                {
                    notificationService.AddNotification(currentUserId, new Notification
                    {
                        Type = NotificationType.OrderCompleted,
                        Content = $"🎉 Заказ завершен!\n📦 Заказ: {orderId}\n📊 Статус: {statusText}",
                        Timestamp = DateTime.Now,
                        OrderId = orderId.ToString(),
                        UserId = currentUserId.ToString()
                    });
                }
            }
        }
    }
    catch { }
}

void ShowMainMenu()
{
    Console.Clear();
    
    var notifications = notificationService.GetNotifications(currentUserId);
    
    ConsoleUI.ShowHeader("🛒 Гозон - Интернет-магазин");
    
    try
    {
        // Получаем баланс для отображения
        var balanceTask = Task.Run(async () => 
        {
            try
            {
                var response = await apiService.GetAsync<JsonElement>($"/balance/{currentUserId}");
                if (response.Success && response.Data.ValueKind == JsonValueKind.Object)
                {
                    var data = response.Data;
                    if (data.TryGetProperty("balance", out var balanceElement) && balanceElement.ValueKind == JsonValueKind.Number)
                        return balanceElement.GetDecimal();
                    else if (data.TryGetProperty("Balance", out var balanceUpperElement) && balanceUpperElement.ValueKind == JsonValueKind.Number)
                        return balanceUpperElement.GetDecimal();
                }
            }
            catch { }
            return 0m;
        });
        
        balanceTask.Wait(TimeSpan.FromSeconds(5));
        var balance = balanceTask.IsCompletedSuccessfully ? balanceTask.Result : 0m;
        
        Console.WriteLine($"{ConsoleUI.Cyan}👤 Пользователь: {currentUserId}{ConsoleUI.Reset}");
        Console.WriteLine($"{ConsoleUI.Green}💰 Баланс: {balance:F2} ₽{ConsoleUI.Reset}");
        Console.WriteLine($"{ConsoleUI.Yellow}📨 Уведомлений: {notifications.Count}{ConsoleUI.Reset}\n");
    }
    catch
    {
        Console.WriteLine($"{ConsoleUI.Yellow}👤 Текущий пользователь: {currentUserId}{ConsoleUI.Reset}\n");
    }
    
    var menu = new Dictionary<string, string>
    {
        ["1"] = "🛒 Создать заказ",
        ["2"] = "💳 Пополнить баланс",
        ["3"] = "💰 Просмотреть баланс",
        ["4"] = "📋 Мои заказы",
        ["5"] = "🔍 Статус заказа",
        ["6"] = "⚙️ Управление подписками",
        ["7"] = $"📨 Просмотреть уведомления ({notificationService.GetNotifications(currentUserId).Count})",
        ["8"] = "👤 Сменить аккаунт",
        ["9"] = "💾 Экспорт данных",
        ["0"] = "🚪 Выход"
    };
    
    ConsoleUI.ShowMenu(menu);
    Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
}

async Task CreateOrder()
{
    ConsoleUI.ShowHeader("🛒 Создание заказа");
    
    Console.Write($"{ConsoleUI.Green}💰 Сумма заказа:{ConsoleUI.Reset} ");
    if (!inputService.TryParseAmount(Console.ReadLine(), out var amount))
    {
        ConsoleUI.WaitForEnter();
        return;
    }
    
    using var loader = new Loader("Создаю заказ...");
    
    var response = await apiService.PostAsync<JsonElement>("/orders", new
    {
        userId = currentUserId,
        amount = amount
    });
    
    loader.Stop();
    
    if (!response.Success)
    {
        ConsoleUI.ShowError($"Ошибка создания заказа: {response.Error}");
    }
    else
    {
        var data = response.Data;
        
        if (data.TryGetProperty("orderId", out var orderIdElement) &&
            data.TryGetProperty("status", out var statusElement))
        {
            var orderId = Guid.Parse(orderIdElement.GetString()!);
            var status = statusElement.GetString()!;
            
            ConsoleUI.ShowSuccess($"Заказ {orderId} успешно создан!");
            Console.WriteLine($"   💰 Сумма: {amount:F2} ₽");
            Console.WriteLine($"   📊 Статус: {status}");
            Console.WriteLine($"   ⏰ {DateTime.Now:HH:mm:ss}");

            if (signalRService.NotifyOrderCreated)
            {
                var notification = new Notification
                {
                    Type = NotificationType.OrderCreated,
                    Content = $"📦 Заказ создан!\n" +
                             $"📦 Номер: {orderId}\n" +
                             $"💰 Сумма: {amount:F2} ₽\n" +
                             $"📊 Статус: {GetStatusText(status)}",
                    Timestamp = DateTime.Now,
                    OrderId = orderId.ToString(),
                    UserId = currentUserId.ToString()
                };
                
                notificationManager.AddNotification(notification);
            }

            if (signalRService.NotifyPaymentProcessing && 
                (status.ToLower() == "paymentpending" || status.ToLower() == "waitingforpayment"))
            {
                var processingNotification = new Notification
                {
                    Type = NotificationType.PaymentProcessing,
                    Content = $"⏳ Ожидание оплаты\n" +
                             $"📦 Заказ: {orderId}\n" +
                             $"💰 Сумма: {amount:F2} ₽\n" +
                             $"📊 Требуется подтверждение платежа",
                    Timestamp = DateTime.Now.AddSeconds(1),
                    OrderId = orderId.ToString(),
                    UserId = currentUserId.ToString()
                };
                
                notificationManager.AddNotification(processingNotification);
            }
            
            // Автоматически подписываемся на уведомления
            var success = await signalRService.SubscribeToOrderAsync(orderId);
            if (success)
            {
                Console.WriteLine($"\n{ConsoleUI.Green}🔔 Вы подписаны на уведомления по этому заказу{ConsoleUI.Reset}");
            }
            
            Console.WriteLine($"{ConsoleUI.Yellow}⚠️  Сумма {amount:F2} ₽ будет списана при подтверждении платежа{ConsoleUI.Reset}");
        }
        else
        {
            ConsoleUI.ShowWarning($"Неожиданный формат ответа");
        }
    }
    
    ConsoleUI.WaitForEnter();
}

async Task TopUpBalance()
{
    ConsoleUI.ShowHeader("💳 Пополнение баланса");
    
    Console.Write($"{ConsoleUI.Green}➕ Сумма пополнения:{ConsoleUI.Reset} ");
    if (!inputService.TryParseAmount(Console.ReadLine(), out var amount))
    {
        ConsoleUI.WaitForEnter();
        return;
    }
    
    using var loader = new Loader("Пополняю баланс...");
    
    var response = await apiService.PostAsync<JsonElement>("/topup", new
    {
        userId = currentUserId,
        amount = amount
    });
    
    loader.Stop();
    
    if (!response.Success)
    {
        ConsoleUI.ShowError($"Ошибка пополнения: {response.Error}");
    }
    else
    {
        var data = response.Data!;
        decimal newBalance = amount;
        
        if (data.TryGetProperty("balance", out var balanceElement) && balanceElement.ValueKind == JsonValueKind.Number)
            newBalance = balanceElement.GetDecimal();
        else if (data.TryGetProperty("Balance", out var balanceUpperElement) && balanceUpperElement.ValueKind == JsonValueKind.Number)
            newBalance = balanceUpperElement.GetDecimal();
        
        ConsoleUI.ShowSuccess($"Баланс пополнен на {amount:F2} ₽!");
        Console.WriteLine($"💰 Новый баланс: {newBalance:F2} ₽");
        Console.WriteLine($"⏰ {DateTime.Now:HH:mm:ss}");
        
        // Добавляем локальное уведомление о пополнении баланса
        var notification = new Notification
        {
            Type = NotificationType.BalanceUpdated,
            Content = $"💰 Баланс пополнен!\n" +
                     $"➕ Сумма: {amount:F2} ₽\n" +
                     $"💰 Новый баланс: {newBalance:F2} ₽\n" +
                     $"📝 Пополнение успешно",
            Timestamp = DateTime.Now,
            OrderId = null,
            UserId = currentUserId.ToString()
        };
        
        notificationManager.AddNotification(notification);
    }
    
    ConsoleUI.WaitForEnter();
}

void ExportDataMenu()
{
    while (true)
    {
        ConsoleUI.ShowHeader("💾 Экспорт данных");
        
        var menu = new Dictionary<string, string>
        {
            ["1"] = "📨 Экспорт уведомлений",
            ["2"] = "📋 Экспорт истории заказов",
            ["0"] = "⬅️ Назад"
        };
        
        ConsoleUI.ShowMenu(menu);
        Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
        
        var choice = Console.ReadLine()?.Trim();
        
        switch (choice)
        {
            case "1":
                ExportNotifications();
                break;
            case "2":
                ExportOrdersHistory().Wait();
                break;
            case "0":
                return;
            default:
                ConsoleUI.ShowWarning("Неверный выбор");
                ConsoleUI.WaitForEnter();
                break;
        }
    }
}

async Task ViewBalance()
{
    using var loader = new Loader("Загружаю баланс...");
    
    var response = await apiService.GetAsync<JsonElement>($"/balance/{currentUserId}");
    
    loader.Stop();
    
    if (!response.Success)
    {
        ConsoleUI.ShowError($"Ошибка получения баланса: {response.Error}");
    }
    else
    {
        var data = response.Data!;
        decimal balance = 0;
        
        if (data.TryGetProperty("balance", out var balanceElement) && balanceElement.ValueKind == JsonValueKind.Number)
            balance = balanceElement.GetDecimal();
        else if (data.TryGetProperty("Balance", out var balanceUpperElement) && balanceUpperElement.ValueKind == JsonValueKind.Number)
            balance = balanceUpperElement.GetDecimal();
        
        ConsoleUI.ShowHeader("💰 Текущий баланс");
        Console.WriteLine($"{ConsoleUI.Green}{balance:F2} ₽{ConsoleUI.Reset}");
        Console.WriteLine($"\n{ConsoleUI.Yellow}⏰ {DateTime.Now:HH:mm:ss}{ConsoleUI.Reset}");
    }
    
    ConsoleUI.WaitForEnter();
}

async Task ListOrders()
{
    using var loader = new Loader("Загружаю заказы...");
    
    var response = await apiService.GetAsync<JsonElement>($"/orders?userId={currentUserId}");
    
    loader.Stop();
    
    if (!response.Success)
    {
        ConsoleUI.ShowError($"Ошибка получения заказов: {response.Error}");
        ConsoleUI.WaitForEnter();
        return;
    }
    
    var data = response.Data!;
    var orders = new List<OrderInfo>();
    
    if (data.ValueKind == JsonValueKind.Array)
    {
        foreach (var element in data.EnumerateArray())
        {
            try
            {
                var order = new OrderInfo
                {
                    Id = Guid.Parse(element.GetProperty("id").GetString()!),
                    Amount = element.GetProperty("amount").GetDecimal(),
                    Status = element.GetProperty("status").GetString()!,
                    CreatedAt = DateTime.Parse(element.GetProperty("createdAt").GetString()!)
                };
                
                if (element.TryGetProperty("updatedAt", out var updatedAt) && updatedAt.ValueKind != JsonValueKind.Null)
                {
                    order.UpdatedAt = DateTime.Parse(updatedAt.GetString()!);
                }
                
                orders.Add(order);
            }
            catch (Exception ex)
            {
                ConsoleUI.ShowWarning($"Ошибка парсинга заказа: {ex.Message}");
            }
        }
    }
    
    // Используем синглтон для настроек
    var settings = DisplaySettingsService.Instance.Settings;
    
    if (settings.ShowAsCards && orders.Any())
    {
        ShowOrdersAsCards(orders);
    }
    else
    {
        ConsoleUI.ShowOrders(orders);
        ConsoleUI.WaitForEnter();
    }
}

void ShowOrdersAsCards(List<OrderInfo> orders)
{
    int currentIndex = 0;
    
    while (true)
    {
        Console.Clear();
        ConsoleUI.ShowHeader($"📦 Мои заказы ({currentIndex + 1}/{orders.Count})");
        
        var order = orders[currentIndex];
        ShowOrderCard(order);
        
        Console.WriteLine($"\n{ConsoleUI.Gray}← [A] Предыдущее • [D] Следующее • [Q] Выйти • [L] Список{ConsoleUI.Reset}");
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
                currentIndex = Math.Min(orders.Count - 1, currentIndex + 1);
                break;
                
            case ConsoleKey.L:
                var settingsService = DisplaySettingsService.Instance;
                settingsService.Settings.ShowAsCards = false;
                settingsService.SaveSettings();
                ConsoleUI.ShowOrders(orders);
                ConsoleUI.WaitForEnter();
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

void ShowOrderCard(OrderInfo order)
{
    var statusColor = order.Status.ToLower() switch
    {
        "finished" or "completed" => ConsoleUI.Green,
        "paymentfailed" or "failed" => ConsoleUI.Red,
        "waitingforfunds" or "processing" or "paymentpending" => ConsoleUI.Yellow,
        "created" => ConsoleUI.Cyan,
        _ => ConsoleUI.Blue
    };
    
    var boxWidth = 56;
    
    Console.WriteLine($"{ConsoleUI.Cyan}╔══════════════════════════════════════════════════════════╗{ConsoleUI.Reset}");
    
    var orderIdText = $"📦 Заказ: {order.Id}";
    var orderIdPadding = boxWidth - orderIdText.Length;
    Console.WriteLine($"{ConsoleUI.Cyan}║ {orderIdText}{new string(' ', Math.Max(0, orderIdPadding))} ║{ConsoleUI.Reset}");
    
    Console.WriteLine($"{ConsoleUI.Cyan}╠══════════════════════════════════════════════════════════╣{ConsoleUI.Reset}");
    
    var amountText = $"💰 Сумма: {order.Amount:F2} ₽";
    var amountPadding = boxWidth - amountText.Length;
    Console.WriteLine($"{ConsoleUI.Cyan}║ {amountText}{new string(' ', Math.Max(0, amountPadding))} ║{ConsoleUI.Reset}");
    
    var statusText = $"📊 Статус: {statusColor}{GetStatusText(order.Status)}{ConsoleUI.Cyan}";
    var statusPadding = boxWidth - (statusText.Length - (ConsoleUI.Reset.Length + ConsoleUI.Cyan.Length));
    Console.WriteLine($"{ConsoleUI.Cyan}║ {statusText}{new string(' ', Math.Max(0, statusPadding))} ║{ConsoleUI.Reset}");
    
    var createdText = $"📅 Создан: {order.CreatedAt:dd.MM.yyyy HH:mm:ss}";
    var createdPadding = boxWidth - createdText.Length;
    Console.WriteLine($"{ConsoleUI.Cyan}║ {createdText}{new string(' ', Math.Max(0, createdPadding))} ║{ConsoleUI.Reset}");
    
    if (order.UpdatedAt.HasValue)
    {
        var updatedText = $"🔄 Обновлен: {order.UpdatedAt.Value:dd.MM.yyyy HH:mm:ss}";
        var updatedPadding = boxWidth - updatedText.Length;
        Console.WriteLine($"{ConsoleUI.Cyan}║ {updatedText}{new string(' ', Math.Max(0, updatedPadding))} ║{ConsoleUI.Reset}");
    }
    
    Console.WriteLine($"{ConsoleUI.Cyan}╚══════════════════════════════════════════════════════════╝{ConsoleUI.Reset}");
}

string GetStatusText(string status)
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

async Task ViewOrderStatus()
{
    ConsoleUI.ShowHeader("Просмотр статуса заказа");
    
    Console.Write($"{ConsoleUI.Green}🔍 ID заказа:{ConsoleUI.Reset} ");
    if (!inputService.TryParseGuid(Console.ReadLine(), out var orderId, "ID заказа"))
    {
        ConsoleUI.WaitForEnter();
        return;
    }
    
    using var loader = new Loader("Проверяю статус...");
    
    var response = await apiService.GetAsync<JsonElement>($"/orders/{orderId}");
    
    loader.Stop();
    
    if (!response.Success)
    {
        ConsoleUI.ShowError($"Ошибка получения статуса: {response.Error}");
    }
    else
    {
        var data = response.Data!;
        
        try
        {
            var order = new OrderInfo
            {
                Id = Guid.Parse(data.GetProperty("id").GetString()!),
                Amount = data.GetProperty("amount").GetDecimal(),
                Status = data.GetProperty("status").GetString()!,
                CreatedAt = DateTime.Parse(data.GetProperty("createdAt").GetString()!)
            };
            
            if (data.TryGetProperty("updatedAt", out var updatedAt) && updatedAt.ValueKind != JsonValueKind.Null)
            {
                order.UpdatedAt = DateTime.Parse(updatedAt.GetString()!);
            }
            
            var statusColor = order.Status.ToLower() switch
            {
                "finished" or "completed" => ConsoleUI.Green,
                "paymentfailed" or "failed" => ConsoleUI.Red,
                "waitingforfunds" or "processing" or "paymentpending" => ConsoleUI.Yellow,
                "created" => ConsoleUI.Cyan,
                _ => ConsoleUI.Blue
            };
            
            ConsoleUI.ShowHeader($"Статус заказа {order.Id}");
            Console.WriteLine($"💰 Сумма: {order.Amount:F2} ₽");
            Console.WriteLine($"📊 Статус: {statusColor}{GetStatusText(order.Status)}{ConsoleUI.Reset}");
            Console.WriteLine($"📅 Создан: {order.CreatedAt:dd.MM.yyyy HH:mm:ss}");
            if (order.UpdatedAt.HasValue)
            {
                Console.WriteLine($"🔄 Обновлен: {order.UpdatedAt.Value:dd.MM.yyyy HH:mm:ss}");
            }
        }
        catch (Exception ex)
        {
            ConsoleUI.ShowError($"Ошибка парсинга ответа: {ex.Message}");
        }
    }
    
    ConsoleUI.WaitForEnter();
}

void ShowNotificationsMenu()
{
    // Устанавливаем флаг, что мы в меню уведомлений
    signalRService.IsInNotificationMenu = true;
    
    // Используем синглтон для настроек
    var settingsService = DisplaySettingsService.Instance;
    var settings = settingsService.Settings;
    
    var viewer = new NotificationViewer(
        notificationService, 
        currentUserId, 
        settings,
        apiService);
    
    while (true)
    {
        var notifications = notificationService.GetNotifications(currentUserId);
        
        ConsoleUI.ShowHeader("Уведомления");
        Console.WriteLine($"{ConsoleUI.Yellow}Всего уведомлений: {notifications.Count}{ConsoleUI.Reset}\n");
        
        var menu = new Dictionary<string, string>
        {
            ["1"] = $"📋 Просмотреть все ({(settings.ShowAsCards ? "карточки" : "список")})",
            ["2"] = "🔍 Просмотреть с фильтром",
            ["3"] = "🗑️ Очистить историю",
            ["4"] = "💾 Экспорт в файл",
            ["5"] = "📊 Статистика уведомлений",
            ["6"] = $"⚙️ Настройки отображения {(settings.ShowAsCards ? "🎴" : "📄")}",
            ["0"] = "Назад"
        };
        
        ConsoleUI.ShowMenu(menu);
        Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
        
        var choice = Console.ReadLine()?.Trim();
        
        switch (choice)
        {
            case "1":
                viewer.ShowNotifications();
                break;
            case "2":
                viewer.ShowFilteredNotifications();
                break;
            case "3":
                if (inputService.Confirm("Вы уверены, что хотите очистить историю уведомлений?"))
                {
                    notificationService.ClearNotifications(currentUserId);
                    ConsoleUI.ShowSuccess("✅ История уведомлений очищена");
                    ConsoleUI.WaitForEnter();
                }
                break;
            case "4":
                ExportNotifications();
                break;
            case "5":
                var notificationsForStats = notificationService.GetNotifications(currentUserId);
                ShowNotificationStats(notificationsForStats);
                break;
            case "6":
                ShowDisplaySettings();
                break;
            case "0":
                // Возвращаем флаг
                signalRService.IsInNotificationMenu = false;
                return;
            default:
                ConsoleUI.ShowWarning("Неверный выбор");
                ConsoleUI.WaitForEnter();
                break;
        }
    }
}

void ShowNotificationStats(List<Notification> notifications)
{
    ConsoleUI.ShowHeader("📊 Статистика уведомлений");
    
    var stats = new Dictionary<NotificationType, int>();
    var categories = new Dictionary<NotificationCategory, int>();
    var todayCount = 0;
    var weekCount = 0;
    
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
        
        // Статистика по времени
        if (notification.Timestamp.Date == DateTime.Today)
            todayCount++;
        
        if (notification.Timestamp >= DateTime.Now.AddDays(-7))
            weekCount++;
    }
    
    Console.WriteLine($"Всего уведомлений: {notifications.Count}");
    Console.WriteLine($"📅 Сегодня: {todayCount}");
    Console.WriteLine($"📅 За неделю: {weekCount}");
    
    Console.WriteLine($"\n📈 По категориям:");
    
    foreach (var category in categories.OrderByDescending(c => c.Value))
    {
        var percentage = notifications.Count > 0 ? (double)category.Value / notifications.Count * 100 : 0;
        Console.WriteLine($"   {GetCategoryIcon(category.Key)} {category.Key}: {category.Value} ({percentage:F1}%)");
    }
    
    Console.WriteLine($"\n📊 По типам:");
    
    foreach (var stat in stats.OrderByDescending(s => s.Value))
    {
        var percentage = notifications.Count > 0 ? (double)stat.Value / notifications.Count * 100 : 0;
        Console.WriteLine($"   {GetNotificationIcon(stat.Key)} {GetNotificationTitle(stat.Key)}: {stat.Value} ({percentage:F1}%)");
    }
    
    ConsoleUI.WaitForEnter();
}

string GetNotificationIcon(NotificationType type)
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

string GetNotificationTitle(NotificationType type)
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

string GetCategoryIcon(NotificationCategory category)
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

NotificationCategory GetNotificationCategory(NotificationType type)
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

void ExportNotifications()
{
    ConsoleUI.ShowHeader("📨 Экспорт уведомлений");
    
    var notifications = notificationService.GetNotifications(currentUserId);
    
    if (!notifications.Any())
    {
        ConsoleUI.ShowInfo("ℹ️ Нет уведомлений для экспорта");
        ConsoleUI.WaitForEnter();
        return;
    }
    
    Console.Write($"{ConsoleUI.Green}📝 Введите имя файла (Enter для автоимени):{ConsoleUI.Reset} ");
    var filePath = Console.ReadLine()?.Trim();
    
    if (string.IsNullOrEmpty(filePath))
    {
        filePath = $"notifications_{currentUserId}_{DateTime.Now:yyyyMMdd_HHmmss}.json";
    }
    else if (!filePath.EndsWith(".json"))
    {
        filePath += ".json";
    }
    
    try
    {
        notificationService.ExportToFile(currentUserId, filePath);
        ConsoleUI.ShowSuccess($"✅ Уведомления экспортированы в файл: {filePath}");
    }
    catch (Exception ex)
    {
        ConsoleUI.ShowError($"❌ Ошибка экспорта: {ex.Message}");
    }
    
    ConsoleUI.WaitForEnter();
}

void ChangeUser()
{
    ConsoleUI.ShowHeader("Смена пользователя");
    
    Console.Write($"{ConsoleUI.Green}Введите новый GUID или Enter для генерации:{ConsoleUI.Reset} ");
    var input = Console.ReadLine()?.Trim();
    
    if (string.IsNullOrEmpty(input))
    {
        currentUserId = Guid.NewGuid();
        signalRService.Dispose();
        
        // Передаем настройки в новый SignalRService
        signalRService = new SignalRService(notificationManager, currentUserId, settingsService);
        signalRService.PopupNotificationsEnabled = settings.ShowPopupNotifications;

        /*
        // Передаем настройки в новый SignalRService
        signalRService = new SignalRService(notificationManager, currentUserId);
        signalRService.NotifyOrderCreated = settings.NotifyOrderCreated;
        signalRService.NotifyPaymentProcessing = settings.NotifyPaymentProcessing;
        signalRService.NotifyPaymentCompleted = settings.NotifyPaymentCompleted;
        signalRService.NotifyOrderCompleted = settings.NotifyOrderCompleted;
        signalRService.NotifyBalanceUpdates = settings.NotifyBalanceUpdates;
        signalRService.NotifyErrors = settings.NotifyErrors;
        signalRService.PopupNotificationsEnabled = settings.ShowPopupNotifications;
        */
        
        ConsoleUI.ShowSuccess($"Новый аккаунт создан: {currentUserId}");
    }
    else if (Guid.TryParse(input, out var newUserId))
    {
        currentUserId = newUserId;
        signalRService.Dispose();
        
        // Передаем настройки в новый SignalRService
        signalRService = new SignalRService(notificationManager, currentUserId, settingsService);
        signalRService.PopupNotificationsEnabled = settings.ShowPopupNotifications;

        /*
        // Передаем настройки в новый SignalRService
        signalRService = new SignalRService(notificationManager, currentUserId);
        signalRService.NotifyOrderCreated = settings.NotifyOrderCreated;
        signalRService.NotifyPaymentProcessing = settings.NotifyPaymentProcessing;
        signalRService.NotifyPaymentCompleted = settings.NotifyPaymentCompleted;
        signalRService.NotifyOrderCompleted = settings.NotifyOrderCompleted;
        signalRService.NotifyBalanceUpdates = settings.NotifyBalanceUpdates;
        signalRService.NotifyErrors = settings.NotifyErrors;
        signalRService.PopupNotificationsEnabled = settings.ShowPopupNotifications;
        */
        
        ConsoleUI.ShowSuccess($"Аккаунт изменен на: {currentUserId}");
    }
    else
    {
        ConsoleUI.ShowError("Неверный формат GUID. Аккаунт не изменен.");
    }
    
    ConsoleUI.WaitForEnter();
}

async Task ManageSubscriptions()
{
    while (true)
    {
        ConsoleUI.ShowHeader("Управление подписками");
        
        var activeSubscriptions = signalRService.GetActiveSubscriptions();
        
        Console.WriteLine($"{ConsoleUI.Yellow}Активные подписки: {activeSubscriptions.Count}{ConsoleUI.Reset}\n");
        
        var menu = new Dictionary<string, string>
        {
            ["1"] = "📋 Показать активные подписки",
            ["2"] = "🔔 Подписаться на новый заказ",
            ["3"] = "🚫 Отписаться от заказа",
            ["4"] = "🔄 Проверить все подписки",
            ["5"] = "📡 Принудительно проверить статусы",
            ["0"] = "Назад"
        };
        
        ConsoleUI.ShowMenu(menu);
        Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
        
        var choice = Console.ReadLine()?.Trim();
        
        switch (choice)
        {
            case "1":
                ShowActiveSubscriptionsList(activeSubscriptions);
                break;
            case "2":
                await SubscribeToNewOrder();
                break;
            case "3":
                await UnsubscribeFromOrder();
                break;
            case "4":
                await CheckAllSubscriptionsAsync(activeSubscriptions);
                break;
            case "5":
                await ForceCheckOrderStatuses(activeSubscriptions);
                break;
            case "0":
                return;
            default:
                ConsoleUI.ShowWarning("Неверный выбор");
                ConsoleUI.WaitForEnter();
                break;
        }
    }
}

async Task ForceCheckOrderStatuses(List<Guid> subscriptions)
{
    if (!subscriptions.Any())
    {
        ConsoleUI.ShowInfo("ℹ️ Нет активных подписок для проверки");
        ConsoleUI.WaitForEnter();
        return;
    }
    
    using var loader = new Loader("Проверяю статусы заказов...");
    
    int checkedCount = 0;
    int notifiedCount = 0;
    
    foreach (var orderId in subscriptions)
    {
        try
        {
            await CheckAndNotifyOrderStatus(orderId);
            checkedCount++;
            notifiedCount++;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Ошибка проверки заказа {orderId}: {ex.Message}");
        }
    }
    
    loader.Stop();
    
    ConsoleUI.ShowSuccess($"✅ Проверено {checkedCount} заказов, отправлено {notifiedCount} уведомлений");
    ConsoleUI.WaitForEnter();
}

void ShowActiveSubscriptionsList(List<Guid> subscriptions)
{
    if (!subscriptions.Any())
    {
        ConsoleUI.ShowInfo("ℹ️ Активных подписок нет");
        ConsoleUI.WaitForEnter();
        return;
    }
    
    ConsoleUI.ShowHeader("Активные подписки");
    
    foreach (var orderId in subscriptions)
    {
        Console.WriteLine($"{ConsoleUI.Cyan}📦 Заказ: {orderId}{ConsoleUI.Reset}");
        
        try
        {
            var response = apiService.GetAsync<JsonElement>($"/orders/{orderId}").Result;
            if (response.Success)
            {
                var data = response.Data!;
                if (data.TryGetProperty("status", out var status))
                {
                    var statusColor = status.GetString()!.ToLower() switch
                    {
                        "finished" or "completed" => ConsoleUI.Green,
                        "paymentfailed" or "failed" => ConsoleUI.Red,
                        "waitingforfunds" or "processing" or "paymentpending" => ConsoleUI.Yellow,
                        "created" => ConsoleUI.Cyan,
                        _ => ConsoleUI.Blue
                    };
                    Console.WriteLine($"   📊 Статус: {statusColor}{GetStatusText(status.GetString()!)}{ConsoleUI.Reset}");
                }
            }
        }
        catch { }
        
        Console.WriteLine();
    }
    
    ConsoleUI.WaitForEnter();
}

async Task CheckAllSubscriptionsAsync(List<Guid> subscriptions)
{
    using var loader = new Loader("Проверяю подписки...");
    
    int checkedCount = 0;
    int failedCount = 0;
    
    foreach (var orderId in subscriptions)
    {
        try
        {
            var success = await signalRService.SubscribeToOrderAsync(orderId);
            if (success)
            {
                checkedCount++;
            }
            else
            {
                failedCount++;
            }
        }
        catch (Exception)
        {
            failedCount++;
        }
    }
    
    loader.Stop();
    
    if (failedCount == 0)
    {
        ConsoleUI.ShowSuccess($"✅ Проверено {checkedCount} подписок, все активны");
    }
    else
    {
        ConsoleUI.ShowWarning($"⚠️ Проверено {checkedCount} подписок, {failedCount} неактивны");
    }
    
    ConsoleUI.WaitForEnter();
}

async Task SubscribeToNewOrder()
{
    ConsoleUI.ShowHeader("Подписка на новый заказ");
    
    Console.Write($"{ConsoleUI.Green}🔍 ID заказа:{ConsoleUI.Reset} ");
    if (!inputService.TryParseGuid(Console.ReadLine(), out var orderId, "ID заказа"))
    {
        ConsoleUI.WaitForEnter();
        return;
    }
    
    using var checkLoader = new Loader("Проверяю заказ...");
    var checkResponse = await apiService.GetAsync<JsonElement>($"/orders/{orderId}");
    checkLoader.Stop();
    
    if (!checkResponse.Success)
    {
        ConsoleUI.ShowError($"❌ Заказ {orderId} не найден или произошла ошибка");
        Console.WriteLine($"   {checkResponse.Error}");
        
        Console.Write($"\n{ConsoleUI.Yellow}⚠️ Хотите все равно подписаться? (да/нет): {ConsoleUI.Reset}");
        var answer = Console.ReadLine()?.Trim().ToLower();
        
        if (answer != "да" && answer != "д" && answer != "yes" && answer != "y")
        {
            ConsoleUI.WaitForEnter();
            return;
        }
    }
    else
    {
        var data = checkResponse.Data!;
        if (data.TryGetProperty("status", out var status))
        {
            var statusColor = status.GetString()!.ToLower() switch
            {
                "finished" or "completed" => ConsoleUI.Green,
                "paymentfailed" or "failed" => ConsoleUI.Red,
                "waitingforfunds" or "processing" or "paymentpending" => ConsoleUI.Yellow,
                "created" => ConsoleUI.Cyan,
                _ => ConsoleUI.Blue
            };
            Console.WriteLine($"\n{ConsoleUI.Cyan}📦 Заказ найден! Текущий статус: {statusColor}{GetStatusText(status.GetString()!)}{ConsoleUI.Reset}");
        }
    }
    
    using var loader = new Loader("Подключаюсь...");
    var success = await signalRService.SubscribeToOrderAsync(orderId);
    loader.Stop();
    
    if (success)
    {
        ConsoleUI.ShowSuccess($"✅ Успешно подписались на обновления заказа {orderId}");
        Console.WriteLine($"{ConsoleUI.Yellow}ℹ️ Вы получите push-уведомления при изменении статуса{ConsoleUI.Reset}");
    }
    else
    {
        ConsoleUI.ShowError($"❌ Не удалось подключиться к серверу уведомлений");
    }
    
    ConsoleUI.WaitForEnter();
}

async Task UnsubscribeFromOrder()
{
    ConsoleUI.ShowHeader("Отписка от заказа");
    
    Console.Write($"{ConsoleUI.Green}🔍 ID заказа:{ConsoleUI.Reset} ");
    if (!inputService.TryParseGuid(Console.ReadLine(), out var orderId, "ID заказа"))
    {
        ConsoleUI.WaitForEnter();
        return;
    }
    
    signalRService.UnsubscribeFromOrder(orderId);
    
    ConsoleUI.ShowSuccess($"✅ Отписались от обновлений заказа {orderId}");
    ConsoleUI.WaitForEnter();
}

async Task ExportOrdersHistory()
{
    ConsoleUI.ShowHeader("📋 Экспорт истории заказов");
    
    Console.Write($"{ConsoleUI.Green}📝 Введите имя файла (Enter для автоимени):{ConsoleUI.Reset} ");
    var fileName = Console.ReadLine()?.Trim();
    
    if (string.IsNullOrEmpty(fileName))
    {
        fileName = $"orders_{currentUserId}_{DateTime.Now:yyyyMMdd_HHmmss}.json";
    }
    else if (!fileName.EndsWith(".json"))
    {
        fileName += ".json";
    }
    
    using var loader = new Loader("Загружаю историю заказов...");
    
    var response = await apiService.GetAsync<JsonElement>($"/orders?userId={currentUserId}");
    
    loader.Stop();
    
    if (!response.Success)
    {
        ConsoleUI.ShowError($"❌ Ошибка получения заказов: {response.Error}");
        ConsoleUI.WaitForEnter();
        return;
    }
    
    try
    {
        int totalCount = 0;
        object? ordersData = null;
        
        if (response.Success && response.Data.ValueKind == JsonValueKind.Array)
        {
            totalCount = response.Data.GetArrayLength();
            ordersData = response.Data;
        }
        
        var exportData = new
        {
            UserId = currentUserId,
            ExportDate = DateTime.Now,
            TotalCount = totalCount,
            Orders = ordersData
        };
        
        var json = JsonSerializer.Serialize(exportData, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        
        if (!Path.IsPathRooted(fileName))
        {
            var exportDir = "/app/export";
            Directory.CreateDirectory(exportDir);
            fileName = Path.Combine(exportDir, fileName);
        }
        
        File.WriteAllText(fileName, json);
        ConsoleUI.ShowSuccess($"✅ История заказов экспортирована в {fileName}");
    }
    catch (Exception ex)
    {
        ConsoleUI.ShowError($"❌ Ошибка экспорта: {ex.Message}");
    }
    
    ConsoleUI.WaitForEnter();
}

void ShowDisplaySettings()
{
    var settingsService = DisplaySettingsService.Instance;
    var settings = settingsService.Settings;
    
    ConsoleUI.ShowHeader("Настройки отображения");
    
    while (true)
    {
        Console.WriteLine($"🎭 Эмодзи: {(settings.ShowEmojis ? "Вкл" : "Выкл")}");
        Console.WriteLine($"🎨 Цвета: {settings.ColorMode}");
        Console.WriteLine($"🔄 Авто-обновление баланса: {(settings.AutoRefreshBalance ? "Вкл" : "Выкл")}");
        Console.WriteLine($"📊 Показывать прогресс: {(settings.ShowProgressAnimation ? "Вкл" : "Выкл")}");
        Console.WriteLine($"🎴 Режим карточек: {(settings.ShowAsCards ? "Вкл" : "Выкл")}");
        Console.WriteLine($"📨 Всплывающие уведомления: {(settings.ShowPopupNotifications ? "Вкл" : "Выкл")}");
        Console.WriteLine($"🔔 Уведомления о создании заказа: {(settings.NotifyOrderCreated ? "Вкл" : "Выкл")}");
        Console.WriteLine($"⏳ Уведомления об обработке платежа: {(settings.NotifyPaymentProcessing ? "Вкл" : "Выкл")}");
        Console.WriteLine($"✅ Уведомления о завершении платежа: {(settings.NotifyPaymentCompleted ? "Вкл" : "Выкл")}");
        Console.WriteLine($"🎉 Уведомления о завершении заказа: {(settings.NotifyOrderCompleted ? "Вкл" : "Выкл")}");
        Console.WriteLine($"💰 Уведомления об обновлении баланса: {(settings.NotifyBalanceUpdates ? "Вкл" : "Выкл")}");
        Console.WriteLine($"❌ Уведомления об ошибках: {(settings.NotifyErrors ? "Вкл" : "Выкл")}");
        Console.WriteLine();
        
        Console.WriteLine("1. Переключить эмодзи");
        Console.WriteLine("2. Сменить цветовой режим");
        Console.WriteLine("3. Переключить авто-обновление баланса");
        Console.WriteLine("4. Переключить показ прогресса");
        Console.WriteLine("5. Переключить режим карточек");
        Console.WriteLine("6. Переключить всплывающие уведомления");
        Console.WriteLine("7. Переключить уведомления о создании заказа");
        Console.WriteLine("8. Переключить уведомления об обработке платежа");
        Console.WriteLine("9. Переключить уведомления о завершении платежа");
        Console.WriteLine("10. Переключить уведомления о завершении заказа");
        Console.WriteLine("11. Переключить уведомления об обновлении баланса");
        Console.WriteLine("12. Переключить уведомления об ошибках");
        Console.WriteLine("13. Сохранить и выйти");
        Console.WriteLine("0. Выйти без сохранения");
        
        Console.Write($"{ConsoleUI.Blue}👉 Выбор:{ConsoleUI.Reset} ");
        var choice = Console.ReadLine()?.Trim();
        
        switch (choice)
        {
            case "1":
                settings.ShowEmojis = !settings.ShowEmojis;
                ConsoleUI.ShowSuccess($"Эмодзи {(settings.ShowEmojis ? "включены" : "выключены")}");
                break;
            case "2":
                settings.ColorMode = settings.ColorMode switch
                {
                    ColorMode.Full => ColorMode.Simple,
                    ColorMode.Simple => ColorMode.Monochrome,
                    _ => ColorMode.Full
                };
                ConsoleUI.ShowSuccess($"Цветовой режим: {settings.ColorMode}");
                break;
            case "3":
                settings.AutoRefreshBalance = !settings.AutoRefreshBalance;
                ConsoleUI.ShowSuccess($"Авто-обновление баланса {(settings.AutoRefreshBalance ? "включено" : "выключено")}");
                break;
            case "4":
                settings.ShowProgressAnimation = !settings.ShowProgressAnimation;
                ConsoleUI.ShowSuccess($"Показ прогресса {(settings.ShowProgressAnimation ? "включен" : "выключен")}");
                break;
            case "5":
                settings.ShowAsCards = !settings.ShowAsCards;
                ConsoleUI.ShowSuccess($"Режим карточек {(settings.ShowAsCards ? "включен" : "выключен")}");
                break;
            case "6":
                settings.ShowPopupNotifications = !settings.ShowPopupNotifications;
                signalRService.PopupNotificationsEnabled = settings.ShowPopupNotifications;
                ConsoleUI.ShowSuccess($"Всплывающие уведомления {(settings.ShowPopupNotifications ? "включены" : "выключены")}");
                break;
            case "7":
                settings.NotifyOrderCreated = !settings.NotifyOrderCreated;
                signalRService.NotifyOrderCreated = settings.NotifyOrderCreated;
                ConsoleUI.ShowSuccess($"Уведомления о создании заказа {(settings.NotifyOrderCreated ? "включены" : "выключены")}");
                break;
            case "8":
                settings.NotifyPaymentProcessing = !settings.NotifyPaymentProcessing;
                signalRService.NotifyPaymentProcessing = settings.NotifyPaymentProcessing;
                ConsoleUI.ShowSuccess($"Уведомления об обработке платежа {(settings.NotifyPaymentProcessing ? "включены" : "выключены")}");
                break;
            case "9":
                settings.NotifyPaymentCompleted = !settings.NotifyPaymentCompleted;
                signalRService.NotifyPaymentCompleted = settings.NotifyPaymentCompleted;
                ConsoleUI.ShowSuccess($"Уведомления о завершении платежа {(settings.NotifyPaymentCompleted ? "включены" : "выключены")}");
                break;
            case "10":
                settings.NotifyOrderCompleted = !settings.NotifyOrderCompleted;
                signalRService.NotifyOrderCompleted = settings.NotifyOrderCompleted;
                ConsoleUI.ShowSuccess($"Уведомления о завершении заказа {(settings.NotifyOrderCompleted ? "включены" : "выключены")}");
                break;
            case "11":
                settings.NotifyBalanceUpdates = !settings.NotifyBalanceUpdates;
                signalRService.NotifyBalanceUpdates = settings.NotifyBalanceUpdates;
                ConsoleUI.ShowSuccess($"Уведомления об обновлении баланса {(settings.NotifyBalanceUpdates ? "включены" : "выключены")}");
                break;
            case "12":
                settings.NotifyErrors = !settings.NotifyErrors;
                signalRService.NotifyErrors = settings.NotifyErrors;
                ConsoleUI.ShowSuccess($"Уведомления об ошибках {(settings.NotifyErrors ? "включены" : "выключены")}");
                break;
            case "13":
                settingsService.SaveSettings();
                signalRService.SaveSettings();
                ConsoleUI.ShowSuccess("Настройки сохранены");
                return;
            case "0":
                return;
            default:
                ConsoleUI.ShowWarning("Неверный выбор");
                break;
        }
        
        ConsoleUI.WaitForEnter("Нажмите Enter для продолжения...");
        Console.Clear();
        ConsoleUI.ShowHeader("Настройки отображения");
    }
}
/*
async Task CheckAndNotifyOrderStatus(Guid orderId)
{
    try
    {
        Console.WriteLine($"🔄 Проверяю статус заказа {orderId}");
        
        var response = await apiService.GetAsync<JsonElement>($"/orders/{orderId}");
        
        if (response.Success)
        {
            var data = response.Data!;
            if (data.TryGetProperty("status", out var statusElement))
            {
                var status = statusElement.GetString()!;
                var statusText = GetStatusText(status);
                
                var existingNotifications = notificationService.GetNotifications(currentUserId);
                var alreadyNotified = existingNotifications.Any(n => 
                    n.OrderId == orderId.ToString() && 
                    n.Content.Contains($"Статус: {statusText}"));
                
                if (!alreadyNotified)
                {
                    notificationService.AddNotification(currentUserId, new Notification
                    {
                        Type = NotificationType.StatusChanged,
                        Content = $"🔄 Изменение статуса заказа\n📦 Заказ: {orderId}\n📊 Новый статус: {statusText}",
                        Timestamp = DateTime.Now,
                        OrderId = orderId.ToString(),
                        UserId = currentUserId.ToString()
                    });
                    
                    Console.WriteLine($"✅ Уведомление отправлено для заказа {orderId}");
                }
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"❌ Ошибка проверки статуса: {ex.Message}");
    }
}
*/