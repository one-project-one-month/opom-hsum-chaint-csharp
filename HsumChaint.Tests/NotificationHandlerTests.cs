using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Donation.Events;
using HsumChaint.Domain.Features.Monastery.Events;
using HsumChaint.Domain.Features.Notification;
using HsumChaint.Domain.Features.Notification.Events;
using HsumChaint.Domain.Features.Notification.Handlers;
using HsumChaint.Domain.Features.Notification.Providers;
using HsumChaint.Domain.Features.Notification.Services;
using HsumChaint.Shared.Authorization;
using HsumChaint.Shared.CommonEnum;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace HsumChaint.Tests;

/// <summary>Unit tests for MediatR notification handlers, publisher isolation, and reminder scheduling.</summary>
public sealed class NotificationHandlerTests
{
    /// <summary>Verifies donation requests notify Owner, Admin, and Editor while excluding Viewer and Donor.</summary>
    [Fact]
    public async Task DonationRequestedHandler_NotifiesOwnerAdminAndEditor_ExcludesViewerAndDonor()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091", "token-owner");
        SeedUser(dbContext, 2, "Admin", "092", "token-admin");
        SeedUser(dbContext, 3, "Editor", "093", "token-editor");
        SeedUser(dbContext, 4, "Viewer", "094", "token-viewer");
        SeedUser(dbContext, 5, "Donor", "095", "token-donor");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "အောင်မြေကျောင်း", CreatedById = 1 });
        dbContext.MonasteryMembers.AddRange(
            new MonasteryMember { UserId = 1, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.OwnerId, IsOwner = true },
            new MonasteryMember { UserId = 2, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.AdminId, IsOwner = false },
            new MonasteryMember { UserId = 3, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.EditorId, IsOwner = false },
            new MonasteryMember { UserId = 4, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.ViewerId, IsOwner = false });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var notificationService = new NotificationService(dbContext, provider.Object);
        var handler = new DonationRequestedNotificationHandler(dbContext, notificationService);

        // Act
        await handler.Handle(new DonationRequestedEvent(100, 10, 5, 1), CancellationToken.None);

        // Assert
        var recipientIds = await dbContext.Notifications.Select(n => n.UserId).OrderBy(id => id).ToListAsync();
        Assert.Equal([1, 2, 3], recipientIds);
        Assert.All(await dbContext.Notifications.ToListAsync(), n =>
        {
            Assert.Equal(NotificationType.Donation, n.Type);
            Assert.Contains("အောင်မြေကျောင်း", n.Message);
        });
        provider.Verify(
            p => p.SendPushAsync(It.IsAny<string>(), NotificationMessages.DonationRequestTitle, It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Exactly(3));
    }

    /// <summary>Verifies accepted donation status notifies the donor with Burmese text and payload metadata.</summary>
    [Fact]
    public async Task DonationStatusChangedHandler_WhenAccepted_NotifiesDonorInBurmese()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Donor", "092", "donor-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "မဟာဂန္ဓာရုံ", CreatedById = 1 });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var notificationService = new NotificationService(dbContext, provider.Object);
        var handler = new DonationStatusChangedNotificationHandler(dbContext, notificationService);

        // Act
        await handler.Handle(new DonationStatusChangedEvent(55, 10, 2, DonationStatus.Accepted, 1), CancellationToken.None);

        // Assert
        var stored = await dbContext.Notifications.SingleAsync();
        Assert.Equal(2, stored.UserId);
        Assert.Equal(NotificationMessages.DonationStatusForDonor("မဟာဂန္ဓာရုံ", DonationStatus.Accepted), stored.Message);
        provider.Verify(
            p => p.SendPushAsync(
                "donor-token",
                NotificationMessages.GetTitleForType(NotificationType.Donation),
                stored.Message,
                It.Is<IReadOnlyDictionary<string, string>>(d => d["donationId"] == "55" && d["status"] == "Accepted"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>Verifies donor-initiated cancellation notifies space managers instead of the donor.</summary>
    [Fact]
    public async Task DonationStatusChangedHandler_WhenCancelledByDonor_NotifiesManagersInsteadOfDonor()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091", "owner-token");
        SeedUser(dbContext, 2, "Editor", "092", "editor-token");
        SeedUser(dbContext, 3, "ဦးဘ", "093", "donor-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "အောင်မြေကျောင်း", CreatedById = 1 });
        dbContext.MonasteryMembers.AddRange(
            new MonasteryMember { UserId = 1, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.OwnerId, IsOwner = true },
            new MonasteryMember { UserId = 2, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.EditorId, IsOwner = false });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new DonationStatusChangedNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // Act
        await handler.Handle(new DonationStatusChangedEvent(77, 10, 3, DonationStatus.Cancelled, 3), CancellationToken.None);

        // Assert
        var notifications = await dbContext.Notifications.OrderBy(n => n.UserId).ToListAsync();
        Assert.Equal([1, 2], notifications.Select(n => n.UserId).ToList());
        Assert.All(notifications, n => Assert.Contains("ဦးဘ", n.Message));
    }

    /// <summary>Verifies manager-initiated cancellation notifies the donor.</summary>
    [Fact]
    public async Task DonationStatusChangedHandler_WhenCancelledByManager_NotifiesDonor()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Donor", "092", "donor-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "အောင်မြေကျောင်း", CreatedById = 1 });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new DonationStatusChangedNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // Act
        await handler.Handle(new DonationStatusChangedEvent(78, 10, 2, DonationStatus.Cancelled, 1), CancellationToken.None);

        // Assert
        var stored = await dbContext.Notifications.SingleAsync();
        Assert.Equal(2, stored.UserId);
        Assert.Equal(NotificationMessages.DonationStatusForDonor("အောင်မြေကျောင်း", DonationStatus.Cancelled), stored.Message);
    }

    /// <summary>Verifies self-recorded manual donations do not send a self-notification.</summary>
    [Fact]
    public async Task DonationRecordedHandler_WhenRecordedBySelf_DoesNotNotify()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091", "owner-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "အောင်မြေကျောင်း", CreatedById = 1 });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new DonationRecordedNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // Act
        await handler.Handle(new DonationRecordedEvent(90, 10, 1, 1, 1), CancellationToken.None);

        // Assert
        Assert.Empty(dbContext.Notifications);
        provider.Verify(
            p => p.SendPushAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>Verifies sending an invitation notifies the invited user with space and role names.</summary>
    [Fact]
    public async Task InvitationSentHandler_NotifiesInvitedUserInBurmese()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Invitee", "092", "invitee-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "ရွှေတောင်ကျောင်း", CreatedById = 1 });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new InvitationSentNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // Act
        await handler.Handle(new InvitationSentEvent(12, 10, 2, 1, SpaceRoles.EditorId), CancellationToken.None);

        // Assert
        var stored = await dbContext.Notifications.SingleAsync();
        Assert.Equal(2, stored.UserId);
        Assert.Equal(NotificationType.Invitation, stored.Type);
        Assert.Equal(NotificationMessages.InvitationSent("ရွှေတောင်ကျောင်း", SpaceRoles.Editor), stored.Message);
    }

    /// <summary>Verifies responding to an invitation notifies the inviter.</summary>
    [Fact]
    public async Task InvitationRespondedHandler_NotifiesInviterWhenAccepted()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091", "owner-token");
        SeedUser(dbContext, 2, "ဦးပဏ္ဍိတ", "092");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "ရွှေတောင်ကျောင်း", CreatedById = 1 });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new InvitationRespondedNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // Act
        await handler.Handle(new InvitationRespondedEvent(12, 10, 2, 1, Accepted: true), CancellationToken.None);

        // Assert
        var stored = await dbContext.Notifications.SingleAsync();
        Assert.Equal(1, stored.UserId);
        Assert.Equal(NotificationMessages.InvitationResponded("ဦးပဏ္ဍိတ", "ရွှေတောင်ကျောင်း", true), stored.Message);
    }

    /// <summary>Verifies role updates and member removal notify the affected member.</summary>
    [Fact]
    public async Task MemberRoleChangedAndRemovedHandlers_NotifyTargetMember()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Member", "092", "member-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "ရွှေတောင်ကျောင်း", CreatedById = 1 });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var notificationService = new NotificationService(dbContext, provider.Object);
        var roleHandler = new MemberRoleChangedNotificationHandler(dbContext, notificationService);
        var removeHandler = new MemberRemovedNotificationHandler(dbContext, notificationService);

        // Act
        await roleHandler.Handle(new MemberRoleChangedEvent(10, 2, SpaceRoles.AdminId, 1), CancellationToken.None);
        await removeHandler.Handle(new MemberRemovedEvent(10, 2, 1), CancellationToken.None);

        // Assert
        var notifications = await dbContext.Notifications.OrderBy(n => n.Id).ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.Equal(NotificationMessages.MemberRoleChanged("ရွှေတောင်ကျောင်း", SpaceRoles.Admin), notifications[0].Message);
        Assert.Equal(NotificationMessages.MemberRemoved("ရွှေတောင်ကျောင်း"), notifications[1].Message);
    }

    /// <summary>Verifies deleting a monastery notifies all members except the deleting owner.</summary>
    [Fact]
    public async Task MonasteryDeletedHandler_NotifiesAllMembersExceptDeleter()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Admin", "092", "admin-token");
        SeedUser(dbContext, 3, "Viewer", "093", "viewer-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "ရွှေတောင်ကျောင်း", CreatedById = 1, IsDeleted = true });
        dbContext.MonasteryMembers.AddRange(
            new MonasteryMember { UserId = 1, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.OwnerId, IsOwner = true },
            new MonasteryMember { UserId = 2, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.AdminId, IsOwner = false },
            new MonasteryMember { UserId = 3, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.ViewerId, IsOwner = false });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new MonasteryDeletedNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // Act
        await handler.Handle(new MonasteryDeletedEvent(10, 1), CancellationToken.None);

        // Assert
        var notifications = await dbContext.Notifications.OrderBy(n => n.UserId).ToListAsync();
        Assert.Equal([2, 3], notifications.Select(n => n.UserId).ToList());
        Assert.All(notifications, n => Assert.Equal(NotificationMessages.MonasteryDeleted("ရွှေတောင်ကျောင်း"), n.Message));
    }

    /// <summary>Verifies invalid FCM tokens are cleared and deleted users are skipped.</summary>
    [Fact]
    public async Task NotifyUsersAsync_ClearsInvalidFcmToken_AndSkipsDeletedUsers()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Valid", "091", "valid-token");
        SeedUser(dbContext, 2, "Stale", "092", "stale-token");
        dbContext.Users.Add(new User { Id = 3, Name = "Deleted", PhoneNumber = "093", Password = "pw", RoleId = 3, FcmToken = "deleted-token", IsDeleted = true });
        await dbContext.SaveChangesAsync();

        var provider = new Mock<IFirebaseNotificationProvider>();
        provider
            .Setup(p => p.SendPushAsync("valid-token", It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PushSendResult.Sent);
        provider
            .Setup(p => p.SendPushAsync("stale-token", It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PushSendResult.InvalidToken);

        var service = new NotificationService(dbContext, provider.Object);

        // Act
        await service.NotifyUsersAsync([1, 2, 3], NotificationType.System, "စမ်းသပ်စာသား", new Dictionary<string, string>());

        // Assert
        Assert.Equal(2, await dbContext.Notifications.CountAsync());
        Assert.Equal("valid-token", (await dbContext.Users.FindAsync(1))?.FcmToken);
        Assert.Null((await dbContext.Users.FindAsync(2))?.FcmToken);
    }

    /// <summary>Verifies pushes use high priority and the Android channel that shows pop-ups.</summary>
    [Fact]
    public void BuildMessage_UsesHighPriorityAndAlertsChannel()
    {
        // Arrange
        var data = new Dictionary<string, string> { ["type"] = "System" };

        // Act
        var message = FirebaseNotificationProvider.BuildMessage("token", "ခေါင်းစဉ်", "စမ်းသပ်စာသား", data);

        // Assert
        Assert.Equal(FirebaseAdmin.Messaging.Priority.High, message.Android.Priority);
        Assert.Equal("hsum_chaint_alerts", message.Android.Notification.ChannelId);
        Assert.Equal("စမ်းသပ်စာသား", message.Notification.Body);
        Assert.Same(data, message.Data);
    }

    /// <summary>Verifies NotificationPublisher catches handler failures so remaining handlers still execute.</summary>
    [Fact]
    public async Task NotificationPublisher_IsolatesHandlerExceptions_AndRunsRemainingHandlers()
    {
        // Arrange
        var logger = new Mock<ILogger<NotificationPublisher>>();
        var publisher = new NotificationPublisher(logger.Object);
        var secondHandlerRan = false;

        var executors = new[]
        {
            new NotificationHandlerExecutor(new object(), (_, _) => throw new InvalidOperationException("Simulated failure")),
            new NotificationHandlerExecutor(new object(), (_, _) =>
            {
                secondHandlerRan = true;
                return Task.CompletedTask;
            })
        };

        // Act
        await publisher.Publish(executors, new DonationRequestedEvent(1, 10, 2, 1), CancellationToken.None);

        // Assert
        Assert.True(secondHandlerRan);
    }

    /// <summary>Verifies default 15:30 MMT pickup window notifies managers and donors for tomorrow's accepted/scheduled donations.</summary>
    [Fact]
    public async Task DonationReminderHandler_DefaultPickupWindow_NotifiesManagersAndDonors()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091", "owner-token");
        SeedUser(dbContext, 2, "Donor", "092", "donor-token");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "အောင်မြေကျောင်း", CreatedById = 1 });
        dbContext.MonasteryMembers.Add(new MonasteryMember { UserId = 1, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.OwnerId, IsOwner = true });

        // Tomorrow in MMT (2026-12-02 09:00 MMT = 2026-12-02 02:30 UTC).
        var tomorrowPickupUtc = new DateTime(2026, 12, 2, 2, 30, 0, DateTimeKind.Utc);
        dbContext.DonorLists.AddRange(
            new DonorList { Id = 1, MonasterySpaceId = 10, DonorId = 2, StatusValue = DonationStatus.Scheduled, PickupTime = tomorrowPickupUtc },
            new DonorList { Id = 2, MonasterySpaceId = 10, DonorId = 2, StatusValue = DonationStatus.Rejected, PickupTime = tomorrowPickupUtc });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new DonationReminderNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // 15:29..15:30 MMT on 2026-12-01 = 08:59..09:00 UTC.
        var windowStartUtc = new DateTime(2026, 12, 1, 8, 59, 0, DateTimeKind.Utc);
        var windowEndUtc = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        // Act
        await handler.Handle(new DonationReminderDueEvent(windowStartUtc, windowEndUtc), CancellationToken.None);

        // Assert
        var notifications = await dbContext.Notifications.OrderBy(n => n.UserId).ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.Equal(1, notifications[0].UserId);
        Assert.Equal(NotificationMessages.PickupReminderForManagers("အောင်မြေကျောင်း", 1), notifications[0].Message);
        Assert.Equal(2, notifications[1].UserId);
        Assert.Equal(NotificationMessages.PickupReminderForDonor("အောင်မြေကျောင်း"), notifications[1].Message);
    }

    /// <summary>Verifies ticks outside the reminder window send no notifications.</summary>
    [Fact]
    public async Task DonationReminderHandler_OutsideWindow_DoesNotNotify()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Donor", "092");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "အောင်မြေကျောင်း", CreatedById = 1 });
        dbContext.MonasteryMembers.Add(new MonasteryMember { UserId = 1, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.OwnerId, IsOwner = true });
        dbContext.DonorLists.Add(new DonorList
        {
            Id = 1,
            MonasterySpaceId = 10,
            DonorId = 2,
            StatusValue = DonationStatus.Scheduled,
            PickupTime = new DateTime(2026, 12, 2, 2, 30, 0, DateTimeKind.Utc)
        });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new DonationReminderNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // 15:30..15:31 MMT (already past 15:30).
        var windowStartUtc = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        var windowEndUtc = new DateTime(2026, 12, 1, 9, 1, 0, DateTimeKind.Utc);

        // Act
        await handler.Handle(new DonationReminderDueEvent(windowStartUtc, windowEndUtc), CancellationToken.None);

        // Assert
        Assert.Empty(dbContext.Notifications);
    }

    /// <summary>Verifies custom UserSetting reminder times override default pickup and dropoff hours.</summary>
    [Fact]
    public async Task DonationReminderHandler_CustomUserSettingTime_HonorsCustomSchedule()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Donor", "092");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "အောင်မြေကျောင်း", CreatedById = 1 });
        dbContext.MonasteryMembers.Add(new MonasteryMember { UserId = 1, MonasterySpaceId = 10, SpaceRoleId = SpaceRoles.OwnerId, IsOwner = true });

        // Custom dropoff reminder at 14:00 MMT for Owner only.
        dbContext.UserSettings.Add(new UserSetting
        {
            UserId = 1,
            DropoffNotificationTime = new DateTime(2026, 1, 1, 14, 0, 0)
        });

        // Today's donation in MMT (2026-12-01 09:00 MMT = 2026-12-01 02:30 UTC).
        dbContext.DonorLists.Add(new DonorList
        {
            Id = 1,
            MonasterySpaceId = 10,
            DonorId = 2,
            StatusValue = DonationStatus.Accepted,
            PickupTime = new DateTime(2026, 12, 1, 2, 30, 0, DateTimeKind.Utc)
        });
        await dbContext.SaveChangesAsync();

        var provider = CreateSuccessfulPushProvider();
        var handler = new DonationReminderNotificationHandler(dbContext, new NotificationService(dbContext, provider.Object));

        // 13:59..14:00 MMT on 2026-12-01 = 07:29..07:30 UTC.
        var windowStartUtc = new DateTime(2026, 12, 1, 7, 29, 0, DateTimeKind.Utc);
        var windowEndUtc = new DateTime(2026, 12, 1, 7, 30, 0, DateTimeKind.Utc);

        // Act
        await handler.Handle(new DonationReminderDueEvent(windowStartUtc, windowEndUtc), CancellationToken.None);

        // Assert
        var stored = await dbContext.Notifications.SingleAsync();
        Assert.Equal(1, stored.UserId);
        Assert.Equal(NotificationType.Hsum_Chaint, stored.Type);
        Assert.Equal(NotificationMessages.DropoffReminderForManagers("အောင်မြေကျောင်း", 1), stored.Message);
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new AppDbContext(options);
        RbacTestData.Seed(context);
        return context;
    }

    private static Mock<IFirebaseNotificationProvider> CreateSuccessfulPushProvider()
    {
        var provider = new Mock<IFirebaseNotificationProvider>();
        provider
            .Setup(p => p.SendPushAsync(
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, string>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(PushSendResult.Sent);
        return provider;
    }

    private static void SeedUser(AppDbContext dbContext, int id, string name, string phone, string? fcmToken = null)
    {
        dbContext.Users.Add(new User
        {
            Id = id,
            Name = name,
            PhoneNumber = phone,
            Password = "pw",
            RoleId = 3,
            FcmToken = fcmToken,
            IsDeleted = false
        });
    }
}
