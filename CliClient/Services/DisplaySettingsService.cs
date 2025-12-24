using System.Text.Json;
using CliClient.UI;

namespace CliClient.Services;

public class DisplaySettingsService
{
    private DisplaySettings _settings;
    private static readonly string SettingsFile = "/app/settings/settings.json";
    
    public DisplaySettingsService()
    {
        _settings = LoadSettings();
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
                    if (!loaded.ShowAsCards) loaded.ShowAsCards = false;
                    if (loaded.NotificationsPerPage <= 0) loaded.NotificationsPerPage = 10;
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Ошибка загрузки настроек: {ex.Message}");
        }
        
        return CreateDefaultSettings();
    }
    
    public void SaveSettings()
    {
        try
        {
            var directory = Path.GetDirectoryName(SettingsFile);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory!);
            }
            
            var json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
            
            File.WriteAllText(SettingsFile, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Ошибка сохранения настроек: {ex.Message}");
        }
    }
    
    private DisplaySettings CreateDefaultSettings()
    {
        return new DisplaySettings
        {
            ShowEmojis = true,
            ColorMode = ColorMode.Full,
            AutoRefreshBalance = true,
            NotificationSound = false,
            ShowProgressAnimation = true,
            ShowAsCards = false,
            NotificationsPerPage = 10
        };
    }
}