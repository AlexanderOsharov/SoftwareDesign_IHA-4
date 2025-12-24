namespace CliClient.UI;

public class DisplaySettings
{
    public bool ShowEmojis { get; set; } = true;
    public ColorMode ColorMode { get; set; } = ColorMode.Full;
    public bool AutoRefreshBalance { get; set; } = true;
    public bool NotificationSound { get; set; } = false;
    public bool ShowProgressAnimation { get; set; } = true;
    public bool ShowAsCards { get; set; } = false;
    public int NotificationsPerPage { get; set; } = 10;
}