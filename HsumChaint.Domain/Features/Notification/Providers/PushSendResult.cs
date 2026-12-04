namespace HsumChaint.Domain.Features.Notification.Providers;

/// <summary>Result of sending a single Firebase push notification.</summary>
public enum PushSendResult
{
    /// <summary>No send result recorded.</summary>
    None = 0,

    /// <summary>The push notification was delivered to Firebase.</summary>
    Sent = 1,

    /// <summary>The device registration token is no longer valid.</summary>
    InvalidToken = 2,

    /// <summary>The push notification failed due to a transient or configuration error.</summary>
    Failed = 3
}
