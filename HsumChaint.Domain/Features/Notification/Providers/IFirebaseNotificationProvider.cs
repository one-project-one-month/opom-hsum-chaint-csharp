namespace HsumChaint.Domain.Features.Notification.Providers;

/// <summary>Sends Firebase Cloud Messaging push notifications.</summary>
public interface IFirebaseNotificationProvider
{
    /// <summary>Sends a push notification to a single device token.</summary>
    Task<PushSendResult> SendPushAsync(
        string deviceToken,
        string? title,
        string? body,
        IReadOnlyDictionary<string, string> data,
        CancellationToken cancellationToken = default);
}
