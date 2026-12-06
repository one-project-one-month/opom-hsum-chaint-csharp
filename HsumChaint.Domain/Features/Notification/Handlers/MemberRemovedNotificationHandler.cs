using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Monastery.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies a member when they are removed from a monastery space.</summary>
public sealed class MemberRemovedNotificationHandler : INotificationHandler<MemberRemovedEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public MemberRemovedNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(MemberRemovedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.MemberUserId == notification.RemovedByUserId)
        {
            return;
        }

        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var message = NotificationMessages.MemberRemoved(spaceName);
        var data = new Dictionary<string, string>
        {
            ["monasterySpaceId"] = notification.MonasterySpaceId.ToString()
        };

        await _notificationService.NotifyUsersAsync(
            [notification.MemberUserId],
            NotificationType.System,
            message,
            data,
            cancellationToken: cancellationToken);
    }
}
