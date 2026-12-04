using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Monastery.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies a member when their space role is changed.</summary>
public sealed class MemberRoleChangedNotificationHandler : INotificationHandler<MemberRoleChangedEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public MemberRoleChangedNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(MemberRoleChangedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.MemberUserId == notification.ChangedByUserId)
        {
            return;
        }

        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var roleName = await NotificationLookup.GetSpaceRoleNameAsync(_dbContext, notification.SpaceRoleId, cancellationToken);
        var message = NotificationMessages.MemberRoleChanged(spaceName, roleName);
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
