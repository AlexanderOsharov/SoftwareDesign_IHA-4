namespace CliClient.UI;

public class DisplaySettings
{
    public bool ShowEmojis { get; set; } = true;
    public ColorMode ColorMode { get; set; } = ColorMode.Full;
    public bool AutoRefreshBalance { get; set; } = true;
    //public bool NotificationSound { get; set; } = false;
    public bool ShowProgressAnimation { get; set; } = true;
    public bool ShowAsCards { get; set; } = false;
    public bool ShowPopupNotifications { get; set; } = false;
    public int NotificationsPerPage { get; set; } = 10;

    // Настройки уведомлений SignalR
    public bool NotifyOrderCreated { get; set; } = true;
    public bool NotifyPaymentProcessing { get; set; } = true;
    public bool NotifyPaymentCompleted { get; set; } = true;
    public bool NotifyOrderCompleted { get; set; } = true;
    public bool NotifyBalanceUpdates { get; set; } = true;
    public bool NotifyErrors { get; set; } = true;
}