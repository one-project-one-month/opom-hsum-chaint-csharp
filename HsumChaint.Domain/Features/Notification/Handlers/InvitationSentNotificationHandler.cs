using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Monastery.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies a user when they are invited to a monastery space.</summary>
public sealed class InvitationSentNotificationHandler : INotificationHandler<InvitationSentEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public InvitationSentNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(InvitationSentEvent notification, CancellationToken cancellationToken)
    {
        if (notification.InvitedUserId == notification.InvitedById)
        {
            return;
        }

        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var roleName = await NotificationLookup.GetSpaceRoleNameAsync(_dbContext, notification.SpaceRoleId, cancellationToken);
        var message = NotificationMessages.InvitationSent(spaceName, roleName);
        var data = new Dictionary<string, string>
        {
            ["invitationId"] = notification.InvitationId.ToString(),
            ["monasterySpaceId"] = notification.MonasterySpaceId.ToString()
        };

        await _notificationService.NotifyUsersAsync(
            [notification.InvitedUserId],
            NotificationType.Invitation,
            message,
            data,
            cancellationToken: cancellationToken);
    }
}
