using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Notification.Events;
using HsumChaint.Domain.Features.Notification.ServiceInterfaces;
using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;
using HsumChaint.Shared.CommonEnum;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace HsumChaint.Domain.Features.Notification.Handlers;

/// <summary>Sends daily pickup and dropoff reminder notifications based on user reminder times.</summary>
public sealed class DonationReminderNotificationHandler : INotificationHandler<DonationReminderDueEvent>
{
    private static readonly TimeSpan MyanmarOffset = TimeSpan.FromHours(6.5);
    private static readonly TimeSpan DefaultPickupReminderTime = new(15, 30, 0);
    private static readonly TimeSpan DefaultDropoffReminderTime = new(22, 0, 0);
    private static readonly int[] ManagerRoleIds =
    [
        SpaceRoles.OwnerId,
        SpaceRoles.AdminId,
        SpaceRoles.EditorId
    ];

    private readonly AppDbContext _dbContext;
    private readonly INotificationService _notificationService;

    /// <summary>Initializes the handler.</summary>
    public DonationReminderNotificationHandler(AppDbContext dbContext, INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    /// <inheritdoc />
    public async Task Handle(DonationReminderDueEvent notification, CancellationToken cancellationToken)
    {
        var windowStartLocal = notification.WindowStartUtc + MyanmarOffset;
        var windowEndLocal = notification.WindowEndUtc + MyanmarOffset;

        if (windowEndLocal <= windowStartLocal)
        {
            return;
        }

        // Pickup reminder (default 15:30 MMT) is for tomorrow's scheduled/accepted donations.
        await ProcessReminderAsync(
            isPickup: true,
            targetLocalDate: windowEndLocal.Date.AddDays(1),
            windowStartLocal: windowStartLocal,
            windowEndLocal: windowEndLocal,
            cancellationToken: cancellationToken);

        // Dropoff reminder (default 22:00 MMT) is for today's scheduled/accepted donations.
        await ProcessReminderAsync(
            isPickup: false,
            targetLocalDate: windowEndLocal.Date,
            windowStartLocal: windowStartLocal,
            windowEndLocal: windowEndLocal,
            cancellationToken: cancellationToken);
    }

    private async Task ProcessReminderAsync(
        bool isPickup,
        DateTime targetLocalDate,
        DateTime windowStartLocal,
        DateTime windowEndLocal,
        CancellationToken cancellationToken)
    {
        var targetStartUtc = targetLocalDate - MyanmarOffset;
        var targetEndUtc = targetLocalDate.AddDays(1) - MyanmarOffset;

        var donations = await _dbContext.DonorLists
            .AsNoTracking()
            .Where(donation => donation.MonasterySpaceId.HasValue
                && (donation.StatusValue == DonationStatus.Accepted || donation.StatusValue == DonationStatus.Scheduled)
                && donation.PickupTime >= targetStartUtc
                && donation.PickupTime < targetEndUtc)
            .Select(donation => new DueDonationItem(donation.MonasterySpaceId, donation.DonorId))
            .ToListAsync(cancellationToken);

        if (donations.Count == 0)
        {
            return;
        }

        var spaceIds = donations
            .Select(donation => donation.MonasterySpaceId)
            .OfType<int>()
            .Distinct()
            .ToList();

        var activeSpaces = await _dbContext.MonasterySpaces
            .AsNoTracking()
            .Where(space => spaceIds.Contains(space.Id) && !space.IsDeleted)
            .ToDictionaryAsync(
                space => space.Id,
                space => space.MonasteryName.NormalizeOptionalString() ?? NotificationLookup.DefaultSpaceName,
                cancellationToken);

        if (activeSpaces.Count == 0)
        {
            return;
        }

        var activeSpaceIds = activeSpaces.Keys.ToList();
        var activeDonations = donations
            .Where(donation => donation.MonasterySpaceId is int spaceId && activeSpaces.ContainsKey(spaceId))
            .ToList();

        var managersBySpace = await GetManagersBySpaceAsync(activeSpaceIds, cancellationToken);
        var candidateUserIds = CollectCandidateUserIds(activeDonations, managersBySpace);
        if (candidateUserIds.Count == 0)
        {
            return;
        }

        var dueUserIds = await GetDueUserIdsAsync(
            candidateUserIds,
            isPickup,
            windowStartLocal,
            windowEndLocal,
            cancellationToken);

        if (dueUserIds.Count == 0)
        {
            return;
        }

        var reminderKind = isPickup ? "pickup" : "dropoff";
        var targetDateText = targetLocalDate.ToString("yyyy-MM-dd");

        foreach (var spaceGroup in activeDonations.GroupBy(donation => donation.MonasterySpaceId))
        {
            if (spaceGroup.Key is not int spaceId)
            {
                continue;
            }

            var spaceName = activeSpaces[spaceId];
            var data = new Dictionary<string, string>
            {
                ["monasterySpaceId"] = spaceId.ToString(),
                ["reminderType"] = reminderKind,
                ["targetDate"] = targetDateText
            };

            if (managersBySpace.TryGetValue(spaceId, out var managerIds))
            {
                var dueManagers = managerIds.Where(dueUserIds.Contains).ToList();
                if (dueManagers.Count > 0)
                {
                    var donorCount = spaceGroup.Count();
                    var managerMessage = isPickup
                        ? NotificationMessages.PickupReminderForManagers(spaceName, donorCount)
                        : NotificationMessages.DropoffReminderForManagers(spaceName, donorCount);

                    await _notificationService.NotifyUsersAsync(
                        dueManagers,
                        NotificationType.Hsum_Chaint,
                        managerMessage,
                        data,
                        cancellationToken: cancellationToken);
                }
            }

            var dueDonors = spaceGroup
                .Select(donation => donation.DonorId)
                .OfType<int>()
                .Distinct()
                .Where(dueUserIds.Contains)
                .ToList();

            if (dueDonors.Count > 0)
            {
                var donorMessage = isPickup
                    ? NotificationMessages.PickupReminderForDonor(spaceName)
                    : NotificationMessages.DropoffReminderForDonor(spaceName);

                await _notificationService.NotifyUsersAsync(
                    dueDonors,
                    NotificationType.Hsum_Chaint,
                    donorMessage,
                    data,
                    cancellationToken: cancellationToken);
            }
        }
    }

    private async Task<Dictionary<int, List<int>>> GetManagersBySpaceAsync(
        IReadOnlyCollection<int> spaceIds,
        CancellationToken cancellationToken)
    {
        var members = await _dbContext.MonasteryMembers
            .AsNoTracking()
            .Where(member => member.MonasterySpaceId.HasValue
                && spaceIds.Contains(member.MonasterySpaceId.Value)
                && member.UserId.HasValue
                && (member.IsOwner == true || ManagerRoleIds.Contains(member.SpaceRoleId)))
            .Select(member => new { member.MonasterySpaceId, member.UserId })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, List<int>>();
        foreach (var member in members)
        {
            if (member.MonasterySpaceId is not int spaceId || member.UserId is not int userId)
            {
                continue;
            }

            if (!result.TryGetValue(spaceId, out var userIds))
            {
                userIds = [];
                result[spaceId] = userIds;
            }

            if (!userIds.Contains(userId))
            {
                userIds.Add(userId);
            }
        }

        return result;
    }

    private static List<int> CollectCandidateUserIds(
        IReadOnlyCollection<DueDonationItem> donations,
        Dictionary<int, List<int>> managersBySpace)
    {
        var userIds = new HashSet<int>();

        foreach (var managerList in managersBySpace.Values)
        {
            foreach (var managerId in managerList)
            {
                userIds.Add(managerId);
            }
        }

        foreach (var donation in donations)
        {
            if (donation.DonorId is int donorId)
            {
                userIds.Add(donorId);
            }
        }

        return userIds.ToList();
    }

    private async Task<HashSet<int>> GetDueUserIdsAsync(
        IReadOnlyCollection<int> candidateUserIds,
        bool isPickup,
        DateTime windowStartLocal,
        DateTime windowEndLocal,
        CancellationToken cancellationToken)
    {
        var settings = await _dbContext.UserSettings
            .AsNoTracking()
            .Where(setting => setting.UserId.HasValue && candidateUserIds.Contains(setting.UserId.Value))
            .ToListAsync(cancellationToken);

        var settingsByUserId = new Dictionary<int, UserSetting>();
        foreach (var setting in settings)
        {
            if (setting.UserId is int userId)
            {
                settingsByUserId.TryAdd(userId, setting);
            }
        }

        var defaultTime = isPickup ? DefaultPickupReminderTime : DefaultDropoffReminderTime;
        var dueUserIds = new HashSet<int>();

        foreach (var userId in candidateUserIds)
        {
            var reminderTime = defaultTime;
            if (settingsByUserId.TryGetValue(userId, out var setting))
            {
                var configuredDateTime = isPickup ? setting.PickupNotificationTime : setting.DropoffNotificationTime;
                if (configuredDateTime.HasValue)
                {
                    reminderTime = configuredDateTime.Value.TimeOfDay;
                }
            }

            if (IsTimeOfDayInWindow(reminderTime, windowStartLocal, windowEndLocal))
            {
                dueUserIds.Add(userId);
            }
        }

        return dueUserIds;
    }

    private static bool IsTimeOfDayInWindow(TimeSpan timeOfDay, DateTime windowStartLocal, DateTime windowEndLocal)
    {
        var sameDayCandidate = windowStartLocal.Date.Add(timeOfDay);
        if (sameDayCandidate > windowStartLocal && sameDayCandidate <= windowEndLocal)
        {
            return true;
        }

        if (windowEndLocal.Date > windowStartLocal.Date)
        {
            var nextDayCandidate = windowEndLocal.Date.Add(timeOfDay);
            return nextDayCandidate > windowStartLocal && nextDayCandidate <= windowEndLocal;
        }

        return false;
    }

    private sealed record DueDonationItem(int? MonasterySpaceId, int? DonorId);
}
