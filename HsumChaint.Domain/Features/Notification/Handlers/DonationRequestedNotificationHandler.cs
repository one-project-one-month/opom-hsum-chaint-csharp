using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Donation.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies space managers when a donor submits a donation request.</summary>
public sealed class DonationRequestedNotificationHandler : INotificationHandler<DonationRequestedEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public DonationRequestedNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(DonationRequestedEvent notification, CancellationToken cancellationToken)
    {
        var managerIds = await NotificationLookup.GetSpaceManagerIdsAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var recipientIds = managerIds.Where(id => id != notification.DonorId).ToList();
        if (recipientIds.Count == 0)
        {
            return;
        }

        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var message = NotificationMessages.DonationRequested(spaceName, notification.MonthsCount);
        var data = new Dictionary<string, string>
        {
            ["donationId"] = notification.DonationId.ToString(),
            ["monasterySpaceId"] = notification.MonasterySpaceId.ToString()
        };

        await _notificationService.NotifyUsersAsync(
            recipientIds,
            NotificationType.Donation,
            message,
            data,
            NotificationMessages.DonationRequestTitle,
            cancellationToken);
    }
}
