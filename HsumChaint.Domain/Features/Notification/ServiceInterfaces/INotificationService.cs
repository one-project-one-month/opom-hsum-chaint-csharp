using HsumChaint.Domain.Features.Notification.DTOs;
using HsumChaint.Shared;
using HsumChaint.Shared.CommonEnum;

namespace HsumChaint.Domain.Features.Notification.ServiceInterfaces;

/// <summary>Manages in-app notifications and push delivery.</summary>
public interface INotificationService
{
    /// <summary>Creates a notification for a single user and sends an FCM push if available.</summary>
    Task<Result<CreateNotificationResponseDto>> SendNotificationAndStore(CreateNotificationRequestDto requestModel, CancellationToken cancellationToken = default);

    /// <summary>Marks a user's notification as read.</summary>
    Task<Result<ReadNotificationResponseDto>> ReadNotification(ReadNotificationRequestDto requestModel, CancellationToken cancellationToken = default);

    /// <summary>Soft-deletes a user's notification.</summary>
    Task<Result<DeleteNotificationResponseDto>> DeleteNotification(DeleteNotificationRequestDto requestModel, CancellationToken cancellationToken = default);

    /// <summary>Stores in-app notifications for active users and sends FCM pushes.</summary>
    Task NotifyUsersAsync(
        IReadOnlyCollection<int> userIds,
        NotificationType type,
        string message,
        IReadOnlyDictionary<string, string> data,
        string? title = null,
        CancellationToken cancellationToken = default);
}
