using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Donation.DTOs;
using HsumChaint.Domain.Features.Donation.Events;
using HsumChaint.Domain.Features.Donation.Services;
using HsumChaint.Shared.Authorization;
using HsumChaint.Shared.CommonEnum;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace HsumChaint.Tests;

public class DonationServiceTests
{
    [Fact]
    public async Task GetDonationStatuses_ReturnsExpectedScheduledLabel()
    {
        // Arrange
        await using var db = CreateDbContext();
        var service = new DonationService(db, Mock.Of<IPublisher>());

        // Act
        var result = await service.GetDonationStatuses();

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        var scheduled = Assert.Single(result.Data, s => s.Id == (int)DonationStatus.Scheduled);
        Assert.Equal("အချိန်သတ်မှတ်ပြီး", scheduled.Label);
    }

    [Fact]
    public async Task CustomRole_ReviewAndSchedulePermissions_AreIndependentAndScoped()
    {
        await using var db = CreateDbContext();
        SeedUser(db, 1, "Owner", "091");
        SeedUser(db, 2, "Custom Reviewer", "092");
        SeedUser(db, 3, "Donor", "093");
        SeedMonastery(db, 10, 1);
        SeedDonation(db, 100, 10, 3, DonationStatus.PendingReview);
        var spaceRole = new SpaceRole { Id = 20, Name = "Custom Reviewer" };
        db.SpaceRoles.Add(spaceRole);
        db.MonasteryMembers.Add(new MonasteryMember { UserId = 2, MonasterySpaceId = 10, SpaceRoleId = 20, SpaceRole = spaceRole });
        var reviewPerm = db.SpacePermissions.Single(p => p.Name == SpacePermissions.DonationReview);
        db.SpaceRolePermissions.Add(new SpaceRolePermission { SpaceRoleId = 20, SpacePermissionId = reviewPerm.Id, SpaceRole = spaceRole, SpacePermission = reviewPerm });
        await db.SaveChangesAsync();
        var publisher = new Mock<IPublisher>();
        var service = new DonationService(db, publisher.Object);
        Assert.True((await service.ReviewDonation(2, 100, new() { Status = DonationStatus.Accepted })).IsSuccess);
        var schedule = new ScheduleDonationRequestDto { PickupTime = DateTime.UtcNow.AddDays(1) };
        Assert.False((await service.ScheduleDonation(2, 100, schedule)).IsSuccess);
        var schedPerm = db.SpacePermissions.Single(p => p.Name == SpacePermissions.DonationSchedule);
        db.SpaceRolePermissions.Add(new SpaceRolePermission { SpaceRoleId = 20, SpacePermissionId = schedPerm.Id, SpaceRole = spaceRole, SpacePermission = schedPerm });
        await db.SaveChangesAsync();
        Assert.True((await service.ScheduleDonation(2, 100, schedule)).IsSuccess);
        SeedDonation(db, 101, 99, 3, DonationStatus.PendingReview);
        await db.SaveChangesAsync();
        Assert.False((await service.ReviewDonation(2, 101, new() { Status = DonationStatus.Accepted })).IsSuccess);
        await service.RequestDonation(3, new() { MonasterySpaceId = 10, DonationType = DonationType.Food, Quantity = 1 });
        publisher.Verify(
            p => p.Publish(
                It.Is<DonationRequestedEvent>(e => e.MonasterySpaceId == 10 && e.DonorId == 3 && e.MonthsCount == 1),
                It.IsAny<CancellationToken>()),
            Times.Once);
        db.SpacePermissions.Single(p => p.Name == SpacePermissions.DonationReview).IsDeleted = true;
        await db.SaveChangesAsync();
        SeedDonation(db, 200, 10, 3, DonationStatus.PendingReview);
        await db.SaveChangesAsync();
        Assert.False((await service.ReviewDonation(2, 200, new() { Status = DonationStatus.Accepted })).IsSuccess);
        Assert.True((await service.ReviewDonation(1, 200, new() { Status = DonationStatus.Accepted })).IsSuccess);
    }

    [Fact]
    public async Task RequestDonation_CreatesPendingDonation_AndNotifiesAdmins()
    {
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Admin", "091");
        SeedUser(dbContext, 2, "Donor", "092");
        SeedMonastery(dbContext, 10, 1);
        await dbContext.SaveChangesAsync();
        var publisher = new Mock<IPublisher>();
        var service = new DonationService(dbContext, publisher.Object);

        var response = await service.RequestDonation(2, new CreateDonationRequestDto
        {
            MonasterySpaceId = 10,
            DonationType = DonationType.Food,
            Quantity = 12,
            Note = "Rice bags"
        });

        Assert.True(response.IsSuccess);
        Assert.Equal(DonationStatus.PendingReview, response.Data!.Status);
        Assert.Equal(2, response.Data.DonorId);
        Assert.Single(dbContext.DonorLists);
        publisher.Verify(
            p => p.Publish(
                It.Is<DonationRequestedEvent>(e => e.DonationId == response.Data.Id && e.MonasterySpaceId == 10 && e.DonorId == 2 && e.MonthsCount == 1),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateManualDonation_AllowsAdmin_AndRecordsReviewer()
    {
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Admin", "091");
        SeedUser(dbContext, 2, "Donor", "092");
        SeedMonastery(dbContext, 10, 1);
        await dbContext.SaveChangesAsync();
        var service = new DonationService(dbContext, Mock.Of<IPublisher>());

        var response = await service.CreateManualDonation(1, new CreateManualDonationRequestDto
        {
            MonasterySpaceId = 10,
            DonorId = 2,
            DonationType = DonationType.Money,
            Amount = 50000
        });

        Assert.True(response.IsSuccess);
        Assert.Equal(DonationStatus.Accepted, response.Data!.Status);
        Assert.Equal(1, response.Data.ReviewerId);
        Assert.NotNull(response.Data.ReviewedAt);
    }

    [Fact]
    public async Task CreateManualDonation_RejectsViewer()
    {
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Viewer", "092");
        SeedMonastery(dbContext, 10, 1);
        dbContext.MonasteryMembers.Add(new MonasteryMember
        {
            UserId = 2,
            MonasterySpaceId = 10,
            SpaceRoleId = SpaceRoles.ViewerId,
            IsOwner = false
        });
        await dbContext.SaveChangesAsync();
        var service = new DonationService(dbContext, Mock.Of<IPublisher>());

        var response = await service.CreateManualDonation(2, new CreateManualDonationRequestDto
        {
            MonasterySpaceId = 10,
            DonorName = "Cash donor",
            DonationType = DonationType.Money,
            Amount = 10000
        });

        Assert.False(response.IsSuccess);
        Assert.Contains("not authorized", response.Message);
    }

    [Fact]
    public async Task ReviewDonation_AcceptsPendingDonation_AndNotifiesDonor()
    {
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Admin", "091");
        SeedUser(dbContext, 2, "Donor", "092", "fcm-token");
        SeedMonastery(dbContext, 10, 1);
        SeedDonation(dbContext, 100, 10, 2, DonationStatus.PendingReview);
        await dbContext.SaveChangesAsync();
        var publisher = new Mock<IPublisher>();
        var service = new DonationService(dbContext, publisher.Object);

        var response = await service.ReviewDonation(1, 100, new ReviewDonationRequestDto
        {
            Status = DonationStatus.Accepted,
            Note = "Accepted"
        });

        Assert.True(response.IsSuccess);
        Assert.Equal(DonationStatus.Accepted, response.Data!.Status);
        Assert.Equal(1, response.Data.ReviewerId);
        publisher.Verify(
            p => p.Publish(
                It.Is<DonationStatusChangedEvent>(e => e.DonationId == 100 && e.MonasterySpaceId == 10 && e.DonorId == 2 && e.Status == DonationStatus.Accepted && e.ChangedByUserId == 1),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ScheduleDonation_AllowsEditor()
    {
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Owner", "091");
        SeedUser(dbContext, 2, "Editor", "092");
        SeedUser(dbContext, 3, "Donor", "093");
        SeedMonastery(dbContext, 10, 1);
        dbContext.MonasteryMembers.Add(new MonasteryMember
        {
            UserId = 2,
            MonasterySpaceId = 10,
            SpaceRoleId = SpaceRoles.EditorId,
            IsOwner = false
        });
        SeedDonation(dbContext, 100, 10, 3, DonationStatus.Accepted);
        await dbContext.SaveChangesAsync();
        var service = new DonationService(dbContext, Mock.Of<IPublisher>());
        var pickupTime = DateTime.UtcNow.AddDays(1);

        var response = await service.ScheduleDonation(2, 100, new ScheduleDonationRequestDto
        {
            PickupTime = pickupTime
        });

        Assert.True(response.IsSuccess);
        Assert.Equal(DonationStatus.Scheduled, response.Data!.Status);
        Assert.Equal(pickupTime, response.Data.PickupTime);
    }

    [Fact]
    public async Task CompleteDonation_MarksDonationCompleted()
    {
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 1, "Admin", "091");
        SeedUser(dbContext, 2, "Donor", "092");
        SeedMonastery(dbContext, 10, 1);
        SeedDonation(dbContext, 100, 10, 2, DonationStatus.Scheduled);
        await dbContext.SaveChangesAsync();
        var service = new DonationService(dbContext, Mock.Of<IPublisher>());

        var response = await service.CompleteDonation(1, 100);

        Assert.True(response.IsSuccess);
        Assert.Equal(DonationStatus.Completed, response.Data!.Status);
        Assert.NotNull(response.Data.CompletedAt);
    }

    [Fact]
    public async Task CancelDonation_AllowsDonorToCancelOwnDonation()
    {
        await using var dbContext = CreateDbContext();
        SeedUser(dbContext, 2, "Donor", "092");
        dbContext.MonasterySpaces.Add(new MonasterySpace { Id = 10, MonasteryName = "Aung Myae" });
        SeedDonation(dbContext, 100, 10, 2, DonationStatus.PendingReview);
        await dbContext.SaveChangesAsync();
        var service = new DonationService(dbContext, Mock.Of<IPublisher>());

        var response = await service.CancelDonation(2, 100);

        Assert.True(response.IsSuccess);
        Assert.Equal(DonationStatus.Cancelled, response.Data!.Status);
    }

    [Fact]
    public async Task CreateBatchManualDonations_CreatesMultipleDonationsAndBatchNotifiesDonors()
    {
        await using var db = CreateDbContext();
        SeedUser(db, 1, "Owner", "091");
        SeedUser(db, 2, "Donor A", "092", "fcm-token-a");
        SeedUser(db, 3, "Donor B", "093", "fcm-token-b");
        SeedMonastery(db, 10, 1);
        await db.SaveChangesAsync();

        var publisher = new Mock<IPublisher>();
        var service = new DonationService(db, publisher.Object);

        var request = new CreateBatchDonationRequestDto
        {
            MonasterySpaceId = 10,
            Donations = new List<CreateManualDonationRequestDto>
            {
                new() { DonorId = 2, DonationType = DonationType.Money, Amount = 10000 },
                new() { DonorId = 3, DonationType = DonationType.Food, Quantity = 5 },
                new() { DonorName = "Walk-in Guest", DonationType = DonationType.Other, CustomDonationType = "Books", Quantity = 2 }
            }
        };

        var response = await service.CreateBatchManualDonations(1, request);

        Assert.True(response.IsSuccess);
        Assert.Equal(3, response.Data!.Count);
        Assert.Equal(3, await db.DonorLists.CountAsync());
        publisher.Verify(
            p => p.Publish(It.Is<DonationRecordedEvent>(e => e.DonorId == 2 && e.MonasterySpaceId == 10 && e.RecordedByUserId == 1), It.IsAny<CancellationToken>()),
            Times.Once);
        publisher.Verify(
            p => p.Publish(It.Is<DonationRecordedEvent>(e => e.DonorId == 3 && e.MonasterySpaceId == 10 && e.RecordedByUserId == 1), It.IsAny<CancellationToken>()),
            Times.Once);
        publisher.Verify(
            p => p.Publish(It.IsAny<DonationRecordedEvent>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task GetDonationStatuses_ReturnsAllSixStatuses_WithBurmeseLabels()
    {
        await using var db = CreateDbContext();
        var service = new DonationService(db, Mock.Of<IPublisher>());
        var response = await service.GetDonationStatuses();

        Assert.True(response.IsSuccess);
        Assert.Equal(6, response.Data!.Count);
        Assert.Equal("PendingReview", response.Data[0].Name);
        Assert.Equal("လျှောက်ထားဆဲ", response.Data[0].Label);
        Assert.Equal("Accepted", response.Data[1].Name);
        Assert.Equal("လျှောက်ထားပြီး", response.Data[1].Label);
        Assert.Equal("Scheduled", response.Data[2].Name);
        Assert.Equal("အချိန်သတ်မှတ်ပြီး", response.Data[2].Label);
        Assert.Equal("Completed", response.Data[3].Name);
        Assert.Equal("လှူဒါန်းမှုပြီးစီး", response.Data[3].Label);
        Assert.Equal("Rejected", response.Data[4].Name);
        Assert.Equal("အလှူလက်မခံပါ", response.Data[4].Label);
        Assert.Equal("Cancelled", response.Data[5].Name);
        Assert.Equal("ရုပ်သိမ်းပြီး", response.Data[5].Label);
    }

    [Fact]
    public async Task UpdateDonationStatus_UpdatesStatus_AndProtectsCompletedStatus()
    {
        await using var db = CreateDbContext();
        SeedUser(db, 1, "Owner", "091", "donor-token");
        SeedUser(db, 2, "Donor", "092", "donor-fcm");
        SeedMonastery(db, 10, 1);
        SeedDonation(db, 100, 10, 2, DonationStatus.PendingReview);
        await db.SaveChangesAsync();

        var publisher = new Mock<IPublisher>();
        var service = new DonationService(db, publisher.Object);

        // Update to Scheduled
        var updateResult = await service.UpdateDonationStatus(1, 100, new UpdateDonationStatusRequestDto
        {
            Status = DonationStatus.Scheduled,
            Note = "Status updated"
        });

        Assert.True(updateResult.IsSuccess);
        Assert.Equal(DonationStatus.Scheduled, updateResult.Data!.Status);
        Assert.Equal("Status updated", updateResult.Data.Note);

        // Complete donation
        var completeResult = await service.UpdateDonationStatus(1, 100, new UpdateDonationStatusRequestDto
        {
            Status = DonationStatus.Completed
        });
        Assert.True(completeResult.IsSuccess);
        Assert.Equal(DonationStatus.Completed, completeResult.Data!.Status);
        Assert.NotNull(completeResult.Data.CompletedAt);

        // Cannot change completed donation to pending review or cancelled
        var invalidChange = await service.UpdateDonationStatus(1, 100, new UpdateDonationStatusRequestDto
        {
            Status = DonationStatus.PendingReview
        });
        Assert.False(invalidChange.IsSuccess);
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

    private static void SeedUser(AppDbContext dbContext, int id, string name, string phone, string? fcmToken = null)
    {
        dbContext.Users.Add(new HsumChaint.Database.Models.User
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

    private static void SeedMonastery(AppDbContext dbContext, int monasteryId, int ownerUserId)
    {
        dbContext.MonasterySpaces.Add(new MonasterySpace
        {
            Id = monasteryId,
            MonasteryName = "Aung Myae",
            CreatedById = ownerUserId
        });
        dbContext.MonasteryMembers.Add(new MonasteryMember
        {
            UserId = ownerUserId,
            MonasterySpaceId = monasteryId,
            SpaceRoleId = SpaceRoles.OwnerId,
            IsOwner = true
        });
    }

    private static void SeedDonation(AppDbContext dbContext, int donationId, int monasteryId, int donorId, DonationStatus status)
    {
        dbContext.DonorLists.Add(new DonorList
        {
            Id = donationId,
            MonasterySpaceId = monasteryId,
            DonorId = donorId,
            DonorName = "Donor",
            DonationType = DonationType.Food.ToString(),
            DonationTypeValue = DonationType.Food,
            Quantity = 1,
            Status = status.ToString(),
            StatusValue = status,
            CreatedAt = DateTime.UtcNow
        });
    }
}
