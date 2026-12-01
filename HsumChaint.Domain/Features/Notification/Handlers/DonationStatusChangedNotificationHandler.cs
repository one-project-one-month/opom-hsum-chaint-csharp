using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Donation.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies the donor or space managers when a donation status changes.</summary>
public sealed class DonationStatusChangedNotificationHandler : INotificationHandler<DonationStatusChangedEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public DonationStatusChangedNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(DonationStatusChangedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.Status == DonationStatus.PendingReview)
        {
            return;
        }

        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var data = new Dictionary<string, string>
        {
            ["donationId"] = notification.DonationId.ToString(),
            ["monasterySpaceId"] = notification.MonasterySpaceId.ToString(),
            ["status"] = notification.Status.ToString()
        };

        var cancelledByDonor = notification.Status == DonationStatus.Cancelled
            && notification.DonorId.HasValue
            && notification.ChangedByUserId == notification.DonorId.Value;

        if (cancelledByDonor)
        {
            await NotifyManagersOfDonorCancellationAsync(notification, spaceName, data, cancellationToken);
            return;
        }

        if (!notification.DonorId.HasValue || notification.DonorId.Value == notification.ChangedByUserId)
        {
            return;
        }

        var message = NotificationMessages.DonationStatusForDonor(spaceName, notification.Status);
        if (message is null)
        {
            return;
        }

        await _notificationService.NotifyUsersAsync(
            [notification.DonorId.Value],
            NotificationType.Donation,
            message,
            data,
            cancellationToken: cancellationToken);
    }

    private async Task NotifyManagersOfDonorCancellationAsync(
        DonationStatusChangedEvent notification,
        string spaceName,
        IReadOnlyDictionary<string, string> data,
        CancellationToken cancellationToken)
    {
        var managerIds = await NotificationLookup.GetSpaceManagerIdsAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var recipientIds = managerIds.Where(id => id != notification.ChangedByUserId).ToList();
        if (recipientIds.Count == 0)
        {
            return;
        }

        var donorName = await NotificationLookup.GetUserNameAsync(_dbContext, notification.ChangedByUserId, cancellationToken);
        var message = NotificationMessages.DonationCancelledByDonor(donorName, spaceName);

        await _notificationService.NotifyUsersAsync(
            recipientIds,
            NotificationType.Donation,
            message,
            data,
            cancellationToken: cancellationToken);
    }
}
