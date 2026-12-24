using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.User.DTOs;
using HsumChaint.Domain.Features.User.ServiceInterfaces;
using Microsoft.EntityFrameworkCore;
using NotificationEntity = HsumChaint.Database.Models.Notification;
using UserEntity = HsumChaint.Database.Models.User;

namespace HsumChaint.Domain.Features.User.Services
{
    public class UserService : IUserService
    {
        private readonly AppDbContext _context;

        public UserService(AppDbContext context)
        {
            _context = context;
        }

        #region GetUserList
        public async Task<PagedResult<UserDto>> GetAllUsers(PaginationRequest? pagination = null, CancellationToken cancellationToken = default)
        {
            var pageNumber = pagination?.PageNumber ?? 1;
            var pageSize = pagination?.PageSize ?? 10;
            if (!pageNumber.TryGetPaginationOffset(pageSize, out var offset))
            {
                return PagedResult<UserDto>.Failure("Page number and page size must be positive and within the supported range.");
            }

            try
            {
                var query = _context.Users.Include(u => u.Role).AsNoTracking().Where(u => u.IsDeleted == false);
                var totalCount = await query.CountAsync(cancellationToken);
                var items = await query.OrderBy(x => x.Id)
                    .Skip(offset)
                    .Take(pageSize)
                    .ToListAsync(cancellationToken);
                var data = items.Select(MapToDto).ToList();
                return PagedResult<UserDto>.Success(data, new Pagination(pageNumber, pageSize, totalCount), "Successfully Retrieved User Lists");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return PagedResult<UserDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }
        #endregion

        #region GetUserById
        public async Task<Result<UserDto>> GetUser(int id, CancellationToken cancellationToken = default)
        {
            try
            {
                var user = await _context.Users.Include(u => u.Role).AsNoTracking()
                    .FirstOrDefaultAsync(u => u.IsDeleted == false && u.Id == id, cancellationToken);
                return user == null
                    ? Result<UserDto>.Failure("User not found")
                    : Result<UserDto>.Success(MapToDto(user), "Successfully Retrieved User");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result<UserDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }
        #endregion

        #region UpdateUser
        public async Task<Result> PutUser(UserDto user, CancellationToken cancellationToken = default)
        {
            try
            {
                var userEntity = MapToEntity(user);
                var existingUser = await _context.Users.FirstOrDefaultAsync(u => u.IsDeleted == false && u.Id == user.Id, cancellationToken);
                if (existingUser == null) return Result.Failure("User not found");
                if (!ValidateForUserUpdate(userEntity, out var errorMessage))
                    return Result.Failure($"User data validation failed: {errorMessage}");
                if (!await _context.Roles.AnyAsync(r => r.Id == user.RoleId && !r.IsDeleted, cancellationToken))
                    return Result.Failure("Role not found.");

                existingUser.Name = userEntity.Name;
                existingUser.PhoneNumber = userEntity.PhoneNumber;
                existingUser.RoleId = userEntity.RoleId;
                existingUser.Email = userEntity.Email;
                existingUser.ContactPhoneNumber = userEntity.ContactPhoneNumber;
                _context.Users.Update(existingUser);
                return await _context.SaveChangesAsync(cancellationToken) > 0
                    ? Result.Success("User updated successfully.")
                    : Result.Failure("Failed to update user data.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result.Failure($"Application Layer Exception: {ex.Message}");
            }
        }
        #endregion

        #region DeleteUser
        /// <summary>
        /// Soft-deletes a user after enforcing self-deletion, last-active-admin, and active monastery ownership guards.
        /// </summary>
        public async Task<Result> DeleteUser(int id, int? actingUserId = null, CancellationToken cancellationToken = default)
        {
            try
            {
                if (actingUserId.HasValue && actingUserId.Value == id)
                {
                    return Result.Failure("You cannot delete your own account.");
                }

                var user = await _context.Users
                    .Include(u => u.Role)
                    .FirstOrDefaultAsync(u => u.Id == id && u.IsDeleted == false, cancellationToken);
                if (user == null)
                {
                    return Result.Failure("User not found");
                }

                if (user.Role != null
                    && string.Equals(user.Role.Name, SystemRoles.Admin, StringComparison.OrdinalIgnoreCase)
                    && await _context.Users.CountAsync(u => u.IsDeleted == false && u.Role != null && u.Role.Name == SystemRoles.Admin && !u.Role.IsDeleted, cancellationToken) <= 1)
                {
                    return Result.Failure("The last active Admin cannot be deleted.");
                }

                if (await _context.MonasteryMembers.AnyAsync(m => m.UserId == id && m.IsOwner == true && m.MonasterySpace != null && !m.MonasterySpace.IsDeleted, cancellationToken))
                {
                    return Result.Failure("A monastery owner cannot be deactivated while owning an active monastery.");
                }

                user.IsDeleted = true;
                user.UpdatedAt = DateTime.UtcNow;
                return await _context.SaveChangesAsync(cancellationToken) > 0
                    ? Result.Success("User deleted successfully.")
                    : Result.Failure("Failed to delete user data.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result.Failure($"Application Layer Exception: {ex.Message}");
            }
        }
        #endregion

        #region Invitation
        public async Task<PagedResult<InvitationDto>> GetUserInvitationList(int id, PaginationRequest? pagination = null, CancellationToken cancellationToken = default)
        {
            var pageNumber = pagination?.PageNumber ?? 1;
            var pageSize = pagination?.PageSize ?? 10;
            if (!pageNumber.TryGetPaginationOffset(pageSize, out var offset))
            {
                return PagedResult<InvitationDto>.Failure("Page number and page size must be positive and within the supported range.");
            }

            try
            {
                var query = _context.Invitations
                    .Include(i => i.SpaceRole)
                    .Include(i => i.MonasterySpace)
                    .Include(i => i.InvitedBy)
                    .Include(i => i.InvitedUser)
                    .AsNoTracking()
                    .Where(i => i.InvitedUserId == id);
                var totalCount = await query.CountAsync(cancellationToken);
                var items = await query.OrderBy(x => x.Id)
                    .Skip(offset)
                    .Take(pageSize)
                    .ToListAsync(cancellationToken);
                var data = items.Select(MapInvitation).ToList();
                return PagedResult<InvitationDto>.Success(data, new Pagination(pageNumber, pageSize, totalCount), "Successfully Retrieved Invitation Lists");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return PagedResult<InvitationDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        public async Task<CursorPagedResult<InvitationDto>> GetUserInvitationFeed(int id, CursorPaginationRequest? pagination = null, CancellationToken cancellationToken = default)
        {
            var pageSize = pagination?.PageSize ?? 15;
            if (!pageSize.IsPositive()) pageSize = 15;

            try
            {
                var query = _context.Invitations
                    .Include(i => i.SpaceRole)
                    .Include(i => i.MonasterySpace)
                    .Include(i => i.InvitedBy)
                    .Include(i => i.InvitedUser)
                    .AsNoTracking()
                    .Where(i => i.InvitedUserId == id);

                if (pagination?.LastId.HasValue == true && pagination.LastId.Value > 0)
                {
                    query = query.Where(x => x.Id > pagination.LastId.Value);
                }

                var items = await query.OrderBy(x => x.Id)
                    .Take(pageSize + 1)
                    .ToListAsync(cancellationToken);

                var hasNextPage = items.Count > pageSize;
                if (hasNextPage)
                {
                    items.RemoveAt(pageSize);
                }

                var data = items.Select(MapInvitation).ToList();
                var nextCursor = hasNextPage ? data.Last().Id : (int?)null;
                var resultPagination = new CursorPagination(nextCursor, hasNextPage, pageSize);

                return CursorPagedResult<InvitationDto>.Success(data, resultPagination, "Successfully Retrieved User's Invitation Feed");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return CursorPagedResult<InvitationDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        public async Task<PagedResult<InvitationDto>> GetInvitedByOtherList(int id, PaginationRequest? pagination = null, CancellationToken cancellationToken = default)
        {
            var pageNumber = pagination?.PageNumber ?? 1;
            var pageSize = pagination?.PageSize ?? 10;
            if (!pageNumber.TryGetPaginationOffset(pageSize, out var offset))
            {
                return PagedResult<InvitationDto>.Failure("Page number and page size must be positive and within the supported range.");
            }

            try
            {
                var query = _context.Invitations
                    .Include(i => i.SpaceRole)
                    .Include(i => i.MonasterySpace)
                    .Include(i => i.InvitedBy)
                    .Include(i => i.InvitedUser)
                    .AsNoTracking()
                    .Where(i => i.InvitedById == id);
                var totalCount = await query.CountAsync(cancellationToken);
                var items = await query.OrderBy(x => x.Id)
                    .Skip(offset)
                    .Take(pageSize)
                    .ToListAsync(cancellationToken);
                var data = items.Select(MapInvitation).ToList();
                return PagedResult<InvitationDto>.Success(data, new Pagination(pageNumber, pageSize, totalCount), "Successfully Retrieved Invited Lists");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return PagedResult<InvitationDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }
        #endregion

        #region Notification
        public async Task<PagedResult<NotificationDto>> GetUserNotificationList(int id, PaginationRequest? pagination = null, CancellationToken cancellationToken = default)
        {
            var pageNumber = pagination?.PageNumber ?? 1;
            var pageSize = pagination?.PageSize ?? 10;
            if (!pageNumber.TryGetPaginationOffset(pageSize, out var offset))
            {
                return PagedResult<NotificationDto>.Failure("Page number and page size must be positive and within the supported range.");
            }

            try
            {
                var query = _context.Notifications.AsNoTracking().Where(n => n.UserId == id && n.IsDeleted == false);
                var totalCount = await query.CountAsync(cancellationToken);
                var items = await query.OrderBy(x => x.Id)
                    .Skip(offset)
                    .Take(pageSize)
                    .ToListAsync(cancellationToken);
                var data = items.Select(MapNotification).ToList();
                return PagedResult<NotificationDto>.Success(data, new Pagination(pageNumber, pageSize, totalCount), "Successfully Retrieved User's Notification Lists");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return PagedResult<NotificationDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        public async Task<CursorPagedResult<NotificationDto>> GetUserNotificationFeed(int id, CursorPaginationRequest? pagination = null, CancellationToken cancellationToken = default)
        {
            var pageSize = pagination?.PageSize ?? 15;
            if (!pageSize.IsPositive()) pageSize = 15;

            try
            {
                var query = _context.Notifications.AsNoTracking().Where(n => n.UserId == id && n.IsDeleted == false);

                if (pagination?.LastId.HasValue == true && pagination.LastId.Value > 0)
                {
                    query = query.Where(x => x.Id < pagination.LastId.Value);
                }

                var items = await query.OrderByDescending(x => x.Id)
                    .Take(pageSize + 1)
                    .ToListAsync(cancellationToken);

                var hasNextPage = items.Count > pageSize;
                if (hasNextPage)
                {
                    items.RemoveAt(pageSize);
                }

                var data = items.Select(MapNotification).ToList();
                var nextCursor = hasNextPage ? data.Last().Id : (int?)null;
                var resultPagination = new CursorPagination(nextCursor, hasNextPage, pageSize);

                return CursorPagedResult<NotificationDto>.Success(data, resultPagination, "Successfully Retrieved User's Notification Feed");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return CursorPagedResult<NotificationDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        public async Task<Result> DeleteUserNotificationList(int id, CancellationToken cancellationToken = default)
        {
            try
            {
                var notifications = await _context.Notifications
                    .Where(n => n.UserId == id && n.IsDeleted == false).ToListAsync(cancellationToken);
                foreach (var notification in notifications) notification.IsDeleted = true;
                await _context.SaveChangesAsync(cancellationToken);
                return Result.Success("User notifications deleted successfully.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result.Failure($"Application Layer Exception: {ex.Message}");
            }
        }
        #endregion

        #region MonkProfile
        public async Task<Result<MonkProfileDto>> GetMonkProfile(int currentUserId, int targetUserId, CancellationToken cancellationToken = default)
        {
            try
            {
                var targetUser = await _context.Users.Include(u => u.Role).AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == targetUserId && u.IsDeleted == false, cancellationToken);
                if (targetUser == null)
                {
                    return Result<MonkProfileDto>.Failure("User not found.");
                }

                if (targetUser.Role == null || !string.Equals(targetUser.Role.Name, SystemRoles.Monk, StringComparison.OrdinalIgnoreCase))
                {
                    return Result<MonkProfileDto>.Failure("User is not a monk.");
                }

                var profile = await _context.MonkProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == targetUserId, cancellationToken);
                var dto = new MonkProfileDto
                {
                    Id = profile?.Id ?? 0,
                    UserId = targetUserId,
                    MonasteryName = profile?.MonasteryName,
                    MonasteryAddress = profile?.MonasteryAddress
                };

                return Result<MonkProfileDto>.Success(dto, "Monk profile retrieved successfully.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result<MonkProfileDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        public async Task<Result<MonkProfileDto>> UpdateMonkProfile(int currentUserId, int targetUserId, UpdateMonkProfileRequestDto request, CancellationToken cancellationToken = default)
        {
            try
            {
                if (request == null)
                {
                    return Result<MonkProfileDto>.Failure("Request data is required.");
                }

                var targetUser = await _context.Users.Include(u => u.Role)
                    .FirstOrDefaultAsync(u => u.Id == targetUserId && u.IsDeleted == false, cancellationToken);
                if (targetUser == null)
                {
                    return Result<MonkProfileDto>.Failure("User not found.");
                }

                if (targetUser.Role == null || !string.Equals(targetUser.Role.Name, SystemRoles.Monk, StringComparison.OrdinalIgnoreCase))
                {
                    return Result<MonkProfileDto>.Failure("User is not a monk.");
                }

                var profile = await _context.MonkProfiles.FirstOrDefaultAsync(p => p.UserId == targetUserId, cancellationToken);
                if (profile == null)
                {
                    profile = new MonkProfile
                    {
                        UserId = targetUserId,
                        MonasteryName = request.MonasteryName,
                        MonasteryAddress = request.MonasteryAddress
                    };
                    await _context.MonkProfiles.AddAsync(profile, cancellationToken);
                }
                else
                {
                    if (request.MonasteryName != null)
                    {
                        profile.MonasteryName = request.MonasteryName;
                    }
                    if (request.MonasteryAddress != null)
                    {
                        profile.MonasteryAddress = request.MonasteryAddress;
                    }
                    _context.MonkProfiles.Update(profile);
                }

                await _context.SaveChangesAsync(cancellationToken);

                var dto = new MonkProfileDto
                {
                    Id = profile.Id,
                    UserId = targetUserId,
                    MonasteryName = profile.MonasteryName,
                    MonasteryAddress = profile.MonasteryAddress
                };

                return Result<MonkProfileDto>.Success(dto, "Monk profile updated successfully.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result<MonkProfileDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        public async Task<Result> DeleteMonkProfile(int currentUserId, int targetUserId, CancellationToken cancellationToken = default)
        {
            try
            {
                var targetUser = await _context.Users.Include(u => u.Role)
                    .FirstOrDefaultAsync(u => u.Id == targetUserId && u.IsDeleted == false, cancellationToken);
                if (targetUser == null)
                {
                    return Result.Failure("User not found.");
                }

                if (targetUser.Role == null || !string.Equals(targetUser.Role.Name, SystemRoles.Monk, StringComparison.OrdinalIgnoreCase))
                {
                    return Result.Failure("User is not a monk.");
                }

                var profile = await _context.MonkProfiles.FirstOrDefaultAsync(p => p.UserId == targetUserId, cancellationToken);
                if (profile == null)
                {
                    return Result.Failure("Monk profile not found.");
                }

                _context.MonkProfiles.Remove(profile);
                await _context.SaveChangesAsync(cancellationToken);

                return Result.Success("Monk profile deleted successfully.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        #endregion

        #region UserSettings
        public async Task<Result<UserSettingDto>> GetUserSettings(int currentUserId, int targetUserId, CancellationToken cancellationToken = default)
        {
            try
            {
                var targetUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == targetUserId && u.IsDeleted == false, cancellationToken);
                if (targetUser == null)
                {
                    return Result<UserSettingDto>.Failure("User not found.");
                }

                var setting = await _context.UserSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == targetUserId, cancellationToken);

                var today = DateTime.UtcNow.Date;
                var defaultPickupNoti = today.AddHours(15).AddMinutes(30);
                var defaultDropoffNoti = today.AddHours(22);

                var dto = new UserSettingDto
                {
                    UserId = targetUserId,
                    PickupNotificationTime = setting?.PickupNotificationTime ?? defaultPickupNoti,
                    DropoffNotificationTime = setting?.DropoffNotificationTime ?? defaultDropoffNoti,
                    PickupTime = setting?.PickupTime,
                    DropoffTime = setting?.DropoffTime
                };

                return Result<UserSettingDto>.Success(dto, "User settings retrieved successfully.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result<UserSettingDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }

        public async Task<Result<UserSettingDto>> UpdateUserSettings(int currentUserId, int targetUserId, UpdateUserSettingRequestDto request, CancellationToken cancellationToken = default)
        {
            try
            {
                var targetUser = await _context.Users.FirstOrDefaultAsync(u => u.Id == targetUserId && u.IsDeleted == false, cancellationToken);
                if (targetUser == null)
                {
                    return Result<UserSettingDto>.Failure("User not found.");
                }

                var setting = await _context.UserSettings.FirstOrDefaultAsync(s => s.UserId == targetUserId, cancellationToken);
                if (setting == null)
                {
                    setting = new UserSetting
                    {
                        UserId = targetUserId,
                        PickupNotificationTime = request.PickupNotificationTime,
                        DropoffNotificationTime = request.DropoffNotificationTime,
                        PickupTime = request.PickupTime,
                        DropoffTime = request.DropoffTime
                    };
                    await _context.UserSettings.AddAsync(setting, cancellationToken);
                }
                else
                {
                    setting.PickupNotificationTime = request.PickupNotificationTime;
                    setting.DropoffNotificationTime = request.DropoffNotificationTime;
                    setting.PickupTime = request.PickupTime;
                    setting.DropoffTime = request.DropoffTime;
                    _context.UserSettings.Update(setting);
                }

                await _context.SaveChangesAsync(cancellationToken);

                var dto = new UserSettingDto
                {
                    UserId = targetUserId,
                    PickupNotificationTime = setting.PickupNotificationTime,
                    DropoffNotificationTime = setting.DropoffNotificationTime,
                    PickupTime = setting.PickupTime,
                    DropoffTime = setting.DropoffTime
                };

                return Result<UserSettingDto>.Success(dto, "User settings updated successfully.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Result<UserSettingDto>.Failure($"Application Layer Exception: {ex.Message}");
            }
        }
        #endregion

        #region PushToken
        /// <inheritdoc />
        public async Task<Result> SavePushToken(int userId, SavePushTokenRequestDto request, CancellationToken cancellationToken = default)
        {
            var token = request.Token.NormalizeOptionalString();
            if (token is null || token.Length > SavePushTokenRequestDto.MaxTokenLength)
            {
                return Result.Failure($"Push token is required and must be {SavePushTokenRequestDto.MaxTokenLength} characters or fewer.");
            }

            var users = await _context.Users.Where(u => u.Id == userId || u.FcmToken == token).ToListAsync(cancellationToken);
            var currentUser = users.FirstOrDefault(u => u.Id == userId && u.IsDeleted == false);
            if (currentUser is null)
            {
                return Result.Failure("User not found.");
            }

            foreach (var previousUser in users.Where(u => u.Id != userId))
            {
                previousUser.FcmToken = null;
            }

            currentUser.FcmToken = token;
            await _context.SaveChangesAsync(cancellationToken);
            return Result.Success("Push token saved successfully.");
        }
        #endregion

        private static UserEntity MapToEntity(UserDto dto)
        {
            return new UserEntity
            {
                Id = dto.Id,
                Name = dto.Name ?? string.Empty,
                PhoneNumber = dto.PhoneNumber ?? string.Empty,
                RoleId = dto.RoleId,
                Email = dto.Email,
                ContactPhoneNumber = dto.ContactPhoneNumber
            };
        }

        private static UserDto MapToDto(UserEntity user)
        {
            return new UserDto
            {
                Id = user.Id,
                Name = user.Name,
                PhoneNumber = user.PhoneNumber,
                RoleId = user.RoleId,
                RoleName = user.Role?.Name,
                Email = user.Email,
                ContactPhoneNumber = user.ContactPhoneNumber
            };
        }

        private static InvitationDto MapInvitation(Invitation invitation)
        {
            return new InvitationDto
            {
                Id = invitation.Id,
                MonasterySpaceId = invitation.MonasterySpaceId,
                MonasterySpaceName = invitation.MonasterySpace?.MonasteryName,
                InvitedUserId = invitation.InvitedUserId,
                InvitedUserName = invitation.InvitedUser?.Name,
                InvitedById = invitation.InvitedById,
                InvitedByName = invitation.InvitedBy?.Name,
                SpaceRoleId = invitation.SpaceRoleId,
                SpaceRoleName = invitation.SpaceRole?.Name,
                Status = invitation.Status,
                CreatedAt = invitation.CreatedAt
            };
        }

        private static NotificationDto MapNotification(NotificationEntity notification)
        {
            return new NotificationDto
            {
                Id = notification.Id,
                UserId = notification.UserId,
                Type = notification.Type,
                Message = notification.Message,
                IsRead = notification.IsRead,
                CreatedAt = notification.CreatedAt
            };
        }

        private static bool ValidateForUserUpdate(UserEntity? user, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (user is null)
            {
                errorMessage = "User cannot be null.";
                return false;
            }

            if (!user.Name.TryNormalizeRequiredString(out var normalizedName))
            {
                errorMessage = "User name cannot be null or empty.";
                return false;
            }

            if (!user.PhoneNumber.TryNormalizeRequiredString(out var normalizedPhoneNumber))
            {
                errorMessage = "User phone number cannot be null or empty.";
                return false;
            }

            user.Email = user.Email.NormalizeOptionalString();
            if (!user.Email.IsValidEmail())
            {
                errorMessage = "User email address is invalid.";
                return false;
            }

            user.Name = normalizedName;
            user.PhoneNumber = normalizedPhoneNumber;
            user.ContactPhoneNumber = user.ContactPhoneNumber.NormalizeOptionalString();

            return true;
        }
    }
}
