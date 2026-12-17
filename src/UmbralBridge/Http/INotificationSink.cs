namespace UmbralBridge.Companion.Http;

internal interface INotificationSink
{
    void ShowNotification(NotificationPayload notification);
}
