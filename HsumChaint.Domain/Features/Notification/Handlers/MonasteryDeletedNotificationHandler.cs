using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Monastery.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies all remaining members when a monastery space is deleted.</summary>
public sealed class MonasteryDeletedNotificationHandler : INotificationHandler<MonasteryDeletedEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public MonasteryDeletedNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(MonasteryDeletedEvent notification, CancellationToken cancellationToken)
    {
        var memberIds = await NotificationLookup.GetSpaceMemberIdsAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var recipientIds = memberIds.Where(id => id != notification.DeletedByUserId).ToList();
        if (recipientIds.Count == 0)
        {
            return;
        }

        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var message = NotificationMessages.MonasteryDeleted(spaceName);
        var data = new Dictionary<string, string>
        {
            ["monasterySpaceId"] = notification.MonasterySpaceId.ToString()
        };

        await _notificationService.NotifyUsersAsync(
            recipientIds,
            NotificationType.System,
            message,
            data,
            cancellationToken: cancellationToken);
    }
}
