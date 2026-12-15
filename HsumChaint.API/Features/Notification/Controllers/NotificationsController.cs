using HsumChaint.API.Extensions;
using HsumChaint.Domain.Features.Notification.DTOs;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HsumChaint.API.Features.Notification.Controllers;

/// <summary>
/// Authenticated endpoints for creating, reading, and deleting user notifications.
/// </summary>
[Route("api/v1/[controller]")]
[ApiController]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly INotificationService _notificationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationsController"/> class.
    /// </summary>
    public NotificationsController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    /// <summary>
    /// Creates and optionally dispatches a notification for the target user.
    /// </summary>
    [Route("create")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateNotificationRequestDto requestModel, CancellationToken cancellationToken)
    {
        if (requestModel == null || requestModel.UserId <= 0)
        {
            return BadRequest(new { message = "Invalid request data." });
        }

        if (!CanManageNotification(requestModel.UserId, allowManagePermission: true))
        {
            return Forbid();
        }

        var notiResponse = await _notificationService.SendNotificationAndStore(requestModel, cancellationToken);
        return notiResponse.ToActionResult();
    }

    /// <summary>
    /// Marks a notification as read for the target user.
    /// </summary>
    [Route("read-noti")]
    [HttpPatch]
    public async Task<IActionResult> ReadNoti([FromBody] ReadNotificationRequestDto requestModel, CancellationToken cancellationToken)
    {
        if (requestModel == null || requestModel.NotificationId <= 0 || requestModel.UserId <= 0)
        {
            return BadRequest(new { message = "Invalid request data. NotificationId and UserId are required." });
        }

        if (!CanManageNotification(requestModel.UserId, allowManagePermission: false))
        {
            return Forbid();
        }

        var response = await _notificationService.ReadNotification(requestModel, cancellationToken);
        return response.ToActionResult();
    }

    /// <summary>
    /// Soft-deletes a notification for the target user.
    /// </summary>
    [Route("delete")]
    [HttpDelete]
    public async Task<IActionResult> Delete([FromBody] DeleteNotificationRequestDto requestModel, CancellationToken cancellationToken)
    {
        if (requestModel == null || requestModel.NotificationId <= 0 || requestModel.UserId <= 0)
        {
            return BadRequest(new { message = "Invalid request data. NotificationId and UserId are required." });
        }

        if (!CanManageNotification(requestModel.UserId, allowManagePermission: false))
        {
            return Forbid();
        }

        var response = await _notificationService.DeleteNotification(requestModel, cancellationToken);
        return response.ToActionResult();
    }

    private bool CanManageNotification(int targetUserId, bool allowManagePermission)
    {
        var currentUserId = User.GetCurrentUserId();
        if (!currentUserId.HasValue)
        {
            return false;
        }

        if (currentUserId.Value == targetUserId || User.IsInRole(SystemRoles.Admin))
        {
            return true;
        }

        return allowManagePermission && User.HasClaim("permission", Permissions.Notification.Manage);
    }
}

