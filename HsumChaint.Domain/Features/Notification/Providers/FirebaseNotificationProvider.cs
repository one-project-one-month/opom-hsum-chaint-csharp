using FirebaseAdmin.Messaging;
using Microsoft.Extensions.Logging;

namespace HsumChaint.Domain.Features.Notification.Providers;

/// <summary>Firebase Admin SDK implementation of <see cref="IFirebaseNotificationProvider"/>.</summary>
public sealed class FirebaseNotificationProvider : IFirebaseNotificationProvider
{
    /// <summary>High-importance channel created by the Android app (MainActivity.kt). Both sides must use the same ID.</summary>
    public const string AndroidChannelId = "hsum_chaint_alerts";

    private readonly ILogger<FirebaseNotificationProvider> _logger;

    /// <summary>Initializes the Firebase notification provider.</summary>
    public FirebaseNotificationProvider(ILogger<FirebaseNotificationProvider> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<PushSendResult> SendPushAsync(
        string deviceToken,
        string? title,
        string? body,
        IReadOnlyDictionary<string, string> data,
        CancellationToken cancellationToken = default)
    {
        var messaging = FirebaseMessaging.DefaultInstance;
        if (messaging is null)
        {
            _logger.LogWarning("FirebaseMessaging is not configured. Skipping push notification.");
            return PushSendResult.Failed;
        }

        var message = BuildMessage(deviceToken, title, body, data);

        try
        {
            await messaging.SendAsync(message, cancellationToken);
            return PushSendResult.Sent;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (FirebaseMessagingException ex) when (ex.MessagingErrorCode is MessagingErrorCode.Unregistered or MessagingErrorCode.SenderIdMismatch)
        {
            _logger.LogWarning(ex, "FCM device token is invalid ({ErrorCode}) and will be cleared.", ex.MessagingErrorCode);
            return PushSendResult.InvalidToken;
        }
        catch (FirebaseMessagingException ex)
        {
            _logger.LogWarning(ex, "FCM push failed with error code {ErrorCode}.", ex.MessagingErrorCode);
            return PushSendResult.Failed;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error while sending FCM push notification.");
            return PushSendResult.Failed;
        }
    }

    /// <summary>Builds a message that Android shows as a pop-up right away, even when the phone is idle.</summary>
    public static Message BuildMessage(string deviceToken, string? title, string? body, IReadOnlyDictionary<string, string> data)
    {
        return new Message
        {
#pragma warning disable CS0618 // Existing clients persist legacy FCM registration tokens; migrate them to FIDs before changing this property.
            Token = deviceToken,
#pragma warning restore CS0618
            Notification = new FirebaseAdmin.Messaging.Notification
            {
                Title = title,
                Body = body
            },
            Data = data,
            Android = new AndroidConfig
            {
                Priority = Priority.High,
                Notification = new AndroidNotification { ChannelId = AndroidChannelId }
            }
        };
    }
}
