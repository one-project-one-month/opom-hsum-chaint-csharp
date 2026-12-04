using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Donation.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies a donor when a monastery records a manual donation on their behalf.</summary>
public sealed class DonationRecordedNotificationHandler : INotificationHandler<DonationRecordedEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public DonationRecordedNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(DonationRecordedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.DonorId == notification.RecordedByUserId)
        {
            return;
        }

        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var message = NotificationMessages.DonationRecorded(spaceName, notification.MonthsCount);
        var data = new Dictionary<string, string>
        {
            ["donationId"] = notification.DonationId.ToString(),
            ["monasterySpaceId"] = notification.MonasterySpaceId.ToString()
        };

        await _notificationService.NotifyUsersAsync(
            [notification.DonorId],
            NotificationType.Donation,
            message,
            data,
            cancellationToken: cancellationToken);
    }
}
