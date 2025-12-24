using System.Text.Json;
using CliClient.UI;

namespace CliClient.Services;

public class DisplaySettingsService
{
    private DisplaySettings _settings;
    private static readonly string SettingsFile = "/app/settings/settings.json";
    
    // Статический экземпляр для синглтона
    private static DisplaySettingsService? _instance;
    
    // Делаем конструктор публичным
    public DisplaySettingsService()
    {
        _settings = LoadSettings();
    }
    
    public static DisplaySettingsService Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new DisplaySettingsService();
            }
            return _instance;
        }
    }
    
    public DisplaySettings Settings => _settings;
    
    private DisplaySettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                var json = File.ReadAllText(SettingsFile);
                var loaded = JsonSerializer.Deserialize<DisplaySettings>(json);
                if (loaded != null)
                {
                    return loaded;
                }
            }
        }
        catch (Exception)
        {
            // Без сообщения об ошибке
        }
        
        return CreateDefaultSettings();
    }
    
    public void SaveSettings()
    {
        try
        {
            var directory = Path.GetDirectoryName(SettingsFile);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            
            var json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            
            File.WriteAllText(SettingsFile, json);
        }
        catch (Exception)
        {
            // Без сообщения об ошибке
        }
    }
    
    private DisplaySettings CreateDefaultSettings()
    {
        return new DisplaySettings
        {
            ShowEmojis = true,
            ColorMode = ColorMode.Full,
            AutoRefreshBalance = true,
            ShowProgressAnimation = true,
            ShowAsCards = false,
            ShowPopupNotifications = true,
            NotificationsPerPage = 10,
            NotifyOrderCreated = true,
            NotifyPaymentProcessing = true,
            NotifyPaymentCompleted = true,
            NotifyOrderCompleted = true,
            NotifyBalanceUpdates = true,
            NotifyErrors = true
        };
    }
}