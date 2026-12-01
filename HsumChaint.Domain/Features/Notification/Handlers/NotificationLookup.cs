using HsumChaint.Database.Models;
using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;
using Microsoft.EntityFrameworkCore;

namespace HsumChaint.Domain.Features.Notification.Handlers;

internal static class NotificationLookup
{
    public const string DefaultSpaceName = "Monastery";
    private const string DefaultUserName = "User";
    private const string DefaultRoleName = "Member";

    private static readonly int[] ManagerRoleIds =
    [
        SpaceRoles.OwnerId,
        SpaceRoles.AdminId,
        SpaceRoles.EditorId
    ];

    public static async Task<List<int>> GetSpaceManagerIdsAsync(
        AppDbContext dbContext,
        int monasterySpaceId,
        CancellationToken cancellationToken)
    {
        var userIds = await dbContext.MonasteryMembers
            .AsNoTracking()
            .Where(member => member.MonasterySpaceId == monasterySpaceId
                && (member.IsOwner == true || ManagerRoleIds.Contains(member.SpaceRoleId)))
            .Select(member => member.UserId)
            .ToListAsync(cancellationToken);

        return userIds.OfType<int>().Distinct().ToList();
    }

    public static async Task<List<int>> GetSpaceMemberIdsAsync(
        AppDbContext dbContext,
        int monasterySpaceId,
        CancellationToken cancellationToken)
    {
        var userIds = await dbContext.MonasteryMembers
            .AsNoTracking()
            .Where(member => member.MonasterySpaceId == monasterySpaceId)
            .Select(member => member.UserId)
            .ToListAsync(cancellationToken);

        return userIds.OfType<int>().Distinct().ToList();
    }

    public static async Task<string> GetSpaceNameAsync(
        AppDbContext dbContext,
        int monasterySpaceId,
        CancellationToken cancellationToken)
    {
        var spaceName = await dbContext.MonasterySpaces
            .AsNoTracking()
            .Where(space => space.Id == monasterySpaceId)
            .Select(space => space.MonasteryName)
            .FirstOrDefaultAsync(cancellationToken);

        return spaceName.NormalizeOptionalString() ?? DefaultSpaceName;
    }

    public static async Task<string> GetUserNameAsync(
        AppDbContext dbContext,
        int userId,
        CancellationToken cancellationToken)
    {
        var userName = await dbContext.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.Name)
            .FirstOrDefaultAsync(cancellationToken);

        return userName.NormalizeOptionalString() ?? DefaultUserName;
    }

    public static async Task<string> GetSpaceRoleNameAsync(
        AppDbContext dbContext,
        int spaceRoleId,
        CancellationToken cancellationToken)
    {
        var roleName = await dbContext.SpaceRoles
            .AsNoTracking()
            .Where(role => role.Id == spaceRoleId)
            .Select(role => role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        return roleName.NormalizeOptionalString() ?? DefaultRoleName;
    }
}
