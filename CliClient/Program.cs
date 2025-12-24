using CliClient;
using CliClient.Services;
using CliClient.Models;
using CliClient.UI;
using System.Text.Json;

// Инициализация сервисов
var apiService = new ApiService("http://api-gateway:80");
var notificationService = new NotificationService();
var inputService = new InputService();
var signalRService = new SignalRService(notificationService, Guid.NewGuid());

// Текущий пользователь
Guid currentUserId = Guid.NewGuid();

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
            ShowMainMenu();
            var choice = Console.ReadLine()?.Trim();
            
            switch (choice)
            {
                case "1": await CreateOrder(); break;
                case "2": await TopUpBalance(); break;
                case "3": await ViewBalance(); break;
                case "4": await ListOrders(); break;
                case "5": await ViewOrderStatus(); break;
                case "6": await ManageSubscriptions(); break;
                case "7": ShowNotificationsMenu(); break;
                case "8": ChangeUser(); break;
                case "9": ExportDataMenu(); break;
                case "0": 
                    Console.WriteLine("👋 До свидания!");
                    return;
                default: 
                    ConsoleUI.ShowWarning("Неверный выбор");
                    ConsoleUI.WaitForEnter();
                    break;
            }
        }
        catch (Exception ex)
        {
            ConsoleUI.ShowError($"Критическая ошибка: {ex.Message}");
            ConsoleUI.WaitForEnter();
        }
    }
}

void ShowMainMenu()
{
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
        
        balanceTask.Wait(TimeSpan.FromSeconds(3));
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
        notificationService.AddNotification(currentUserId, new Notification
        {
            Type = NotificationType.Error,
            Content = $"Ошибка создания заказа: {response.Error}",
            Timestamp = DateTime.Now,
            UserId = currentUserId.ToString()
        });
    }
    else
    {
        var data = response.Data;
        
        if (data.TryGetProperty("orderId", out var orderIdElement) &&
            data.TryGetProperty("status", out var statusElement))
        {
            var orderId = Guid.Parse(orderIdElement.GetString()!);
            var status = statusElement.GetString()!;
            
            // ✅ Добавляем уведомление о создании заказа
            notificationService.AddNotification(currentUserId, new Notification
            {
                Type = NotificationType.OrderCreated,
                Content = $"📦 Заказ {orderId} успешно создан!\n💰 Сумма: {amount:F2} ₽\n📊 Статус: {status}",
                Timestamp = DateTime.Now,
                OrderId = orderId.ToString(),
                UserId = currentUserId.ToString()
            });
            
            ConsoleUI.ShowSuccess($"Заказ {orderId} успешно создан!");
            Console.WriteLine($"   💰 Сумма: {amount:F2} ₽");
            Console.WriteLine($"   📊 Статус: {status}");
            Console.WriteLine($"   ⏰ {DateTime.Now:HH:mm:ss}");
            
            // Автоматически подписываемся на уведомления
            var success = await signalRService.SubscribeToOrderAsync(orderId);
            if (success)
            {
                Console.WriteLine($"\n{ConsoleUI.Green}🔔 Вы подписаны на уведомления по этому заказу{ConsoleUI.Reset}");
            }
            
            // ✅ Авто-проверка баланса через 2 секунды
            await Task.Delay(2000);
            try
            {
                var balanceResponse = await apiService.GetAsync<JsonElement>($"/balance/{currentUserId}");
                if (balanceResponse.Success)
                {
                    var balanceData = balanceResponse.Data;
                    if (balanceData.TryGetProperty("balance", out var balanceElement))
                    {
                        var newBalance = balanceElement.GetDecimal();
                        Console.WriteLine($"\n{ConsoleUI.Cyan}💰 Авто-обновление: Баланс {newBalance:F2} ₽{ConsoleUI.Reset}");
                    }
                }
            }
            catch { /* Игнорируем ошибки авто-обновления */ }
        }
        else
        {
            ConsoleUI.ShowWarning($"Неожиданный формат ответа: {data}");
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
        notificationService.AddNotification(currentUserId, new Notification
        {
            Type = NotificationType.Error,
            Content = $"Ошибка пополнения баланса: {response.Error}",
            Timestamp = DateTime.Now,
            UserId = currentUserId.ToString()
        });
    }
    else
    {
        var data = response.Data;
        decimal newBalance = amount;
        
        if (data.TryGetProperty("balance", out var balanceElement) && balanceElement.ValueKind == JsonValueKind.Number)
            newBalance = balanceElement.GetDecimal();
        else if (data.TryGetProperty("Balance", out var balanceUpperElement) && balanceUpperElement.ValueKind == JsonValueKind.Number)
            newBalance = balanceUpperElement.GetDecimal();
        
        var notification = new Notification
        {
            Type = NotificationType.BalanceUpdated,
            Content = $"✅ Баланс успешно пополнен на {amount:F2} ₽\n💰 Новый баланс: {newBalance:F2} ₽",
            Timestamp = DateTime.Now,
            UserId = currentUserId.ToString()
        };
        
        notificationService.AddNotification(currentUserId, notification);
        
        ConsoleUI.ShowSuccess($"Баланс пополнен на {amount:F2} ₽!");
        Console.WriteLine($"💰 Новый баланс: {newBalance:F2} ₽");
        Console.WriteLine($"⏰ {DateTime.Now:HH:mm:ss}");
    }
    
    ConsoleUI.WaitForEnter();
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
    
    // ✅ ДОБАВИЛИ выбор режима отображения заказов
    var settingsService = new DisplaySettingsService();
    var settings = settingsService.Settings;
    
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
                var settingsService = new DisplaySettingsService();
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
        "finished" => ConsoleUI.Green,
        "paymentfailed" => ConsoleUI.Red,
        "waitingforfunds" => ConsoleUI.Yellow,
        "paymentpending" => ConsoleUI.Blue,
        _ => ConsoleUI.Cyan
    };
    
    Console.WriteLine($"{ConsoleUI.Cyan}╔════════════════════════════════════════════════════════╗{ConsoleUI.Reset}");
    Console.WriteLine($"{ConsoleUI.Cyan}║ 📦 Заказ: {order.Id,-42} ║{ConsoleUI.Reset}");
    Console.WriteLine($"{ConsoleUI.Cyan}╠════════════════════════════════════════════════════════╣{ConsoleUI.Reset}");
    Console.WriteLine($"{ConsoleUI.Cyan}║ 💰 Сумма: {order.Amount:F2} ₽{ConsoleUI.Reset, -39}");
    Console.WriteLine($"{ConsoleUI.Cyan}║ 📊 Статус: {statusColor}{order.Status,-38}{ConsoleUI.Cyan} ║{ConsoleUI.Reset}");
    Console.WriteLine($"{ConsoleUI.Cyan}║ 📅 Создан: {order.CreatedAt:dd.MM.yyyy HH:mm:ss,-31} ║{ConsoleUI.Reset}");
    if (order.UpdatedAt.HasValue)
    {
        Console.WriteLine($"{ConsoleUI.Cyan}║ 🔄 Обновлен: {order.UpdatedAt.Value:dd.MM.yyyy HH:mm:ss,-27} ║{ConsoleUI.Reset}");
    }
    Console.WriteLine($"{ConsoleUI.Cyan}╚════════════════════════════════════════════════════════╝{ConsoleUI.Reset}");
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
            
            ConsoleUI.ShowHeader($"Статус заказа {order.Id}");
            Console.WriteLine($"💰 Сумма: {order.Amount:F2} ₽");
            Console.WriteLine($"📊 Статус: {order.Status}");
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
    var settingsService = new DisplaySettingsService();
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
            ["5"] = $"⚙️ Настройки отображения {(settings.ShowAsCards ? "🎴" : "📄")}",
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
                ShowDisplaySettings();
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
        signalRService = new SignalRService(notificationService, currentUserId);
        ConsoleUI.ShowSuccess($"Новый аккаунт создан: {currentUserId}");
    }
    else if (Guid.TryParse(input, out var newUserId))
    {
        currentUserId = newUserId;
        signalRService.Dispose();
        signalRService = new SignalRService(notificationService, currentUserId);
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
        
        // Получаем активные подписки из SignalRService
        var activeSubscriptions = signalRService.GetActiveSubscriptions();
        
        Console.WriteLine($"{ConsoleUI.Yellow}Активные подписки: {activeSubscriptions.Count}{ConsoleUI.Reset}\n");
        
        var menu = new Dictionary<string, string>
        {
            ["1"] = "📋 Показать активные подписки",
            ["2"] = "🔔 Подписаться на новый заказ",
            ["3"] = "🚫 Отписаться от заказа",
            ["4"] = "🔄 Проверить все подписки",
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
            case "0":
                return;
            default:
                ConsoleUI.ShowWarning("Неверный выбор");
                ConsoleUI.WaitForEnter();
                break;
        }
    }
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
        
        // Пытаемся получить информацию о заказе
        try
        {
            var response = apiService.GetAsync<JsonElement>($"/orders/{orderId}").Result;
            if (response.Success)
            {
                var data = response.Data!;
                if (data.TryGetProperty("status", out var status))
                {
                    Console.WriteLine($"   📊 Статус: {status}");
                }
            }
        }
        catch { /* Игнорируем ошибки */ }
        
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
        catch (Exception ex)
        {
            failedCount++;
            Console.WriteLine($"❌ Ошибка проверки подписки {orderId}: {ex.Message}");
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
    
    // ПРОВЕРКА: Существует ли заказ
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
        // Показываем информацию о заказе
        var data = checkResponse.Data!;
        if (data.TryGetProperty("status", out var status))
        {
            Console.WriteLine($"\n{ConsoleUI.Cyan}📦 Заказ найден! Текущий статус: {status}{ConsoleUI.Reset}");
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

void ExportData()
{
    ConsoleUI.ShowHeader("Экспорт данных");
    
    var menu = new Dictionary<string, string>
    {
        ["1"] = "Экспорт уведомлений",
        ["2"] = "Экспорт истории заказов",
        ["0"] = "Назад"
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
            ExportOrdersHistory();
            break;
        case "0":
            return;
        default:
            ConsoleUI.ShowWarning("Неверный выбор");
            ConsoleUI.WaitForEnter();
            break;
    }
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
        
        // Для Docker контейнера используем абсолютный путь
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
    var settingsService = new DisplaySettingsService();
    var settings = settingsService.Settings;
    
    ConsoleUI.ShowHeader("Настройки отображения");
    
    while (true)
    {
        Console.WriteLine($"🎭 Эмодзи: {(settings.ShowEmojis ? "Вкл" : "Выкл")}");
        Console.WriteLine($"🎨 Цвета: {settings.ColorMode}");
        Console.WriteLine($"🔄 Авто-обновление баланса: {(settings.AutoRefreshBalance ? "Вкл" : "Выкл")}");
        Console.WriteLine($"🔔 Звук уведомлений: {(settings.NotificationSound ? "Вкл" : "Выкл")}");
        Console.WriteLine($"📊 Показывать прогресс: {(settings.ShowProgressAnimation ? "Вкл" : "Выкл")}");
        Console.WriteLine($"🎴 Режим карточек: {(settings.ShowAsCards ? "Вкл" : "Выкл")}");
        Console.WriteLine();
        
        Console.WriteLine("1. Переключить эмодзи");
        Console.WriteLine("2. Сменить цветовой режим");
        Console.WriteLine("3. Переключить авто-обновление баланса");
        Console.WriteLine("4. Переключить звук уведомлений");
        Console.WriteLine("5. Переключить показ прогресса");
        Console.WriteLine("6. Переключить режим карточек");
        Console.WriteLine("7. Сохранить и выйти");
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
                settings.NotificationSound = !settings.NotificationSound;
                ConsoleUI.ShowSuccess($"Звук уведомлений {(settings.NotificationSound ? "включен" : "выключен")}");
                break;
            case "5":
                settings.ShowProgressAnimation = !settings.ShowProgressAnimation;
                ConsoleUI.ShowSuccess($"Показ прогресса {(settings.ShowProgressAnimation ? "включен" : "выключен")}");
                break;
            case "6":
                settings.ShowAsCards = !settings.ShowAsCards;
                ConsoleUI.ShowSuccess($"Режим карточек {(settings.ShowAsCards ? "включен" : "выключен")}");
                break;
            case "7":
                settingsService.SaveSettings();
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