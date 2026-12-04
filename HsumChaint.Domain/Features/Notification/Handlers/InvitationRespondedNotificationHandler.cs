using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Monastery.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Notifies the inviter when an invitation is accepted or declined.</summary>
public sealed class InvitationRespondedNotificationHandler : INotificationHandler<InvitationRespondedEvent>
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public InvitationRespondedNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(InvitationRespondedEvent notification, CancellationToken cancellationToken)
    {
        if (notification.InvitedById == notification.InvitedUserId)
        {
            return;
        }

        var responderName = await NotificationLookup.GetUserNameAsync(_dbContext, notification.InvitedUserId, cancellationToken);
        var spaceName = await NotificationLookup.GetSpaceNameAsync(_dbContext, notification.MonasterySpaceId, cancellationToken);
        var message = NotificationMessages.InvitationResponded(responderName, spaceName, notification.Accepted);
        var data = new Dictionary<string, string>
        {
            ["invitationId"] = notification.InvitationId.ToString(),
            ["monasterySpaceId"] = notification.MonasterySpaceId.ToString()
        };

        await _notificationService.NotifyUsersAsync(
            [notification.InvitedById],
            NotificationType.Invitation,
            message,
            data,
            cancellationToken: cancellationToken);
    }
}
