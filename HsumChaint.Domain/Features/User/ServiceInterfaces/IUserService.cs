using HsumChaint.Shared;
using HsumChaint.Domain.Features.User.DTOs;

namespace HsumChaint.Domain.Features.User.ServiceInterfaces
{
    public interface IUserService
    {
        Task<PagedResult<UserDto>> GetAllUsers(PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        Task<Result<UserDto>> GetUser(int id, CancellationToken cancellationToken = default);
        Task<Result> PutUser(UserDto user, CancellationToken cancellationToken = default);
        Task<Result> DeleteUser(int id, int? actingUserId = null, CancellationToken cancellationToken = default);
        Task<PagedResult<InvitationDto>> GetUserInvitationList(int id, PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        Task<CursorPagedResult<InvitationDto>> GetUserInvitationFeed(int id, CursorPaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        Task<PagedResult<InvitationDto>> GetInvitedByOtherList(int id, PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        Task<PagedResult<NotificationDto>> GetUserNotificationList(int id, PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        Task<CursorPagedResult<NotificationDto>> GetUserNotificationFeed(int id, CursorPaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        Task<Result> DeleteUserNotificationList(int id, CancellationToken cancellationToken = default);
        Task<Result<MonkProfileDto>> GetMonkProfile(int currentUserId, int targetUserId, CancellationToken cancellationToken = default);
        Task<Result<MonkProfileDto>> UpdateMonkProfile(int currentUserId, int targetUserId, UpdateMonkProfileRequestDto request, CancellationToken cancellationToken = default);
        Task<Result> DeleteMonkProfile(int currentUserId, int targetUserId, CancellationToken cancellationToken = default);
        Task<Result<UserSettingDto>> GetUserSettings(int currentUserId, int targetUserId, CancellationToken cancellationToken = default);
        Task<Result<UserSettingDto>> UpdateUserSettings(int currentUserId, int targetUserId, UpdateUserSettingRequestDto request, CancellationToken cancellationToken = default);

        /// <summary>Saves the push token of the user's phone and removes it from any other user, so a shared phone only receives the current user's notifications.</summary>
        Task<Result> SavePushToken(int userId, SavePushTokenRequestDto request, CancellationToken cancellationToken = default);
    }
}
