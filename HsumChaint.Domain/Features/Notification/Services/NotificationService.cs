using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Notification.DTOs;
using HsumChaint.Domain.Features.Notification.Providers;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared;
using HsumChaint.Shared.CommonEnum;
using Microsoft.EntityFrameworkCore;
using NotificationEntity = HsumChaint.Database.Models.Notification;

namespace HsumChaint.Domain.Features.Notification.Services;

/// <summary>Stores notifications in the database and delivers push notifications via Firebase.</summary>
public class NotificationService : INotificationService
{
    private readonly AppDbContext _dbContext;
    private readonly IFirebaseNotificationProvider _notificationProvider;

    /// <summary>Initializes the notification service.</summary>
    public NotificationService(AppDbContext dbContext, IFirebaseNotificationProvider notificationProvider)
    {
        _dbContext = dbContext;
        _notificationProvider = notificationProvider;
    }

    /// <inheritdoc />
    public async Task<Result<DeleteNotificationResponseDto>> DeleteNotification(DeleteNotificationRequestDto requestModel, CancellationToken cancellationToken = default)
    {
        try
        {
            var notification = await _dbContext.Notifications.FindAsync([requestModel.NotificationId], cancellationToken);

            if (notification is null)
            {
                return Result<DeleteNotificationResponseDto>.Failure("Notification not found.");
            }

            if (notification.UserId != requestModel.UserId)
            {
                return Result<DeleteNotificationResponseDto>.Failure("Unauthorized access to this notification.");
            }

            if (notification.IsDeleted == true)
            {
                return Result<DeleteNotificationResponseDto>.Success(MapDeleteResponse(notification), "Notification is already deleted.");
            }

            notification.IsDeleted = true;

            _dbContext.Notifications.Update(notification);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Result<DeleteNotificationResponseDto>.Success(MapDeleteResponse(notification), "Notification deleted successfully.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<DeleteNotificationResponseDto>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    /// <inheritdoc />
    public async Task<Result<CreateNotificationResponseDto>> SendNotificationAndStore(CreateNotificationRequestDto requestModel, CancellationToken cancellationToken = default)
    {
        try
        {
            var user = await _dbContext.Users.FirstOrDefaultAsync(x => x.Id == requestModel.UserId && x.IsDeleted == false, cancellationToken);
            if (user is null)
            {
                return Result<CreateNotificationResponseDto>.Failure("User not found");
            }

            var notification = MapToEntity(requestModel);

            await _dbContext.Notifications.AddAsync(notification, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            var normalizedDeviceFcmToken = user.FcmToken.NormalizeOptionalString();
            if (normalizedDeviceFcmToken is not null)
            {
                var title = NotificationMessages.GetTitleForType(notification.Type);
                var payloadData = new Dictionary<string, string>
                {
                    ["notificationId"] = notification.Id.ToString(),
                    ["type"] = notification.Type.ToString()
                };

                var sendResult = await _notificationProvider.SendPushAsync(
                    normalizedDeviceFcmToken,
                    title,
                    requestModel.Message,
                    payloadData,
                    cancellationToken);

                if (sendResult == PushSendResult.InvalidToken)
                {
                    user.FcmToken = null;
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
            }

            return Result<CreateNotificationResponseDto>.Success(MapCreateResponse(notification), "Notification added successfully.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<CreateNotificationResponseDto>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    /// <inheritdoc />
    public async Task<Result<ReadNotificationResponseDto>> ReadNotification(ReadNotificationRequestDto requestModel, CancellationToken cancellationToken = default)
    {
        try
        {
            var notification = await _dbContext.Notifications.FindAsync([requestModel.NotificationId], cancellationToken);

            if (notification is null)
            {
                return Result<ReadNotificationResponseDto>.Failure("Notification not found.");
            }

            if (notification.UserId != requestModel.UserId)
            {
                return Result<ReadNotificationResponseDto>.Failure("Unauthorized access to this notification.");
            }

            if (notification.IsRead == true)
            {
                return Result<ReadNotificationResponseDto>.Success(MapReadResponse(notification), "Notification is already read.");
            }

            notification.IsRead = true;

            _dbContext.Notifications.Update(notification);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Result<ReadNotificationResponseDto>.Success(MapReadResponse(notification), "Notification marked as read successfully.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<ReadNotificationResponseDto>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    /// <inheritdoc />
    public async Task NotifyUsersAsync(
        IReadOnlyCollection<int> userIds,
        NotificationType type,
        string message,
        IReadOnlyDictionary<string, string> data,
        string? title = null,
        CancellationToken cancellationToken = default)
    {
        var distinctUserIds = userIds.Distinct().ToList();
        if (distinctUserIds.Count == 0)
        {
            return;
        }

        var activeUsers = await _dbContext.Users
            .Where(user => distinctUserIds.Contains(user.Id) && user.IsDeleted == false)
            .ToListAsync(cancellationToken);

        if (activeUsers.Count == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var notificationsByUserId = new Dictionary<int, NotificationEntity>(activeUsers.Count);

        foreach (var user in activeUsers)
        {
            var entity = new NotificationEntity
            {
                UserId = user.Id,
                Type = type,
                Message = message,
                IsRead = false,
                IsDeleted = false,
                CreatedAt = now
            };

            notificationsByUserId[user.Id] = entity;
        }

        await _dbContext.Notifications.AddRangeAsync(notificationsByUserId.Values, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var pushTitle = title ?? NotificationMessages.GetTitleForType(type);
        var hasInvalidTokens = false;

        foreach (var user in activeUsers)
        {
            var normalizedToken = user.FcmToken.NormalizeOptionalString();
            if (normalizedToken is null)
            {
                continue;
            }

            var payload = new Dictionary<string, string>(data)
            {
                ["notificationId"] = notificationsByUserId[user.Id].Id.ToString(),
                ["type"] = type.ToString()
            };

            var sendResult = await _notificationProvider.SendPushAsync(
                normalizedToken,
                pushTitle,
                message,
                payload,
                cancellationToken);

            if (sendResult == PushSendResult.InvalidToken)
            {
                user.FcmToken = null;
                hasInvalidTokens = true;
            }
        }

        if (hasInvalidTokens)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static NotificationEntity MapToEntity(CreateNotificationRequestDto request)
    {
        return new NotificationEntity
        {
            UserId = request.UserId,
            Type = ResolveNotificationType(request.NotificationType),
            Message = request.Message,
            IsRead = false,
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow
        };
    }

    private static CreateNotificationResponseDto MapCreateResponse(NotificationEntity notification)
    {
        return new CreateNotificationResponseDto
        {
            NotificationId = notification.Id,
            UserId = notification.UserId ?? 0,
            NotificationType = notification.Type.ToString(),
            Message = notification.Message
        };
    }

    private static ReadNotificationResponseDto MapReadResponse(NotificationEntity notification)
    {
        return new ReadNotificationResponseDto
        {
            NotificationId = notification.Id,
            IsRead = notification.IsRead ?? false
        };
    }

    private static DeleteNotificationResponseDto MapDeleteResponse(NotificationEntity notification)
    {
        return new DeleteNotificationResponseDto
        {
            NotificationId = notification.Id,
            IsDeleted = notification.IsDeleted ?? false
        };
    }

    private static NotificationType ResolveNotificationType(string? value)
    {
        if (value.TryParseEnum<NotificationType>(out var parsedType))
        {
            return parsedType;
        }

        return NotificationType.System;
    }
}
