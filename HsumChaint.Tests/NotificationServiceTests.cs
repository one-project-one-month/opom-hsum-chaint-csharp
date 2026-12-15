using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Notification.DTOs;
using HsumChaint.Domain.Features.Notification.Providers;
using HsumChaint.Domain.Features.Notification.Services;
using HsumChaint.Shared.CommonEnum;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using InfrastructureNotification = HsumChaint.Database.Models.Notification;

namespace HsumChaint.Tests;

public class NotificationServiceTests
{
    [Fact]
    public async Task SendNotificationAndStore_ReturnsSuccess_WhenNotificationCanBeCreated()
    {
        await using var dbContext = CreateDbContext();
        dbContext.Users.Add(new HsumChaint.Database.Models.User
        {
            Id = 1,
            Name = "Donor",
            PhoneNumber = "091111111",
            Password = "pw",
            RoleId = 3,
            IsDeleted = false
        });
        await dbContext.SaveChangesAsync();

        var notificationProvider = new Mock<IFirebaseNotificationProvider>();
        var notificationService = new NotificationService(dbContext, notificationProvider.Object);

        var response = await notificationService.SendNotificationAndStore(new CreateNotificationRequestDto
        {
            UserId = 1,
            NotificationType = "donation",
            Message = "A donation was made"
        });

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Data);
        Assert.Equal(1, response.Data!.UserId);
        Assert.Single(dbContext.Notifications);
        notificationProvider.Verify(x => x.SendPushAsync(
            It.IsAny<string>(),
            It.IsAny<string?>(),
            It.IsAny<string?>(),
            It.IsAny<IReadOnlyDictionary<string, string>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ReadNotification_ReturnsSuccess_WhenNotificationExists()
    {
        await using var dbContext = CreateDbContext();
        dbContext.Notifications.Add(new InfrastructureNotification
        {
            Id = 5,
            UserId = 7,
            IsRead = false,
            IsDeleted = false,
            Type = NotificationType.Donation
        });
        await dbContext.SaveChangesAsync();
        var notificationService = new NotificationService(dbContext, Mock.Of<IFirebaseNotificationProvider>());

        var response = await notificationService.ReadNotification(new ReadNotificationRequestDto { UserId = 7, NotificationId = 5 });

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Data);
        Assert.Equal(5, response.Data!.NotificationId);
        Assert.True((await dbContext.Notifications.FindAsync(5))!.IsRead);
    }

    [Fact]
    public async Task DeleteNotification_ReturnsSuccess_WhenNotificationCanBeDeleted()
    {
        await using var dbContext = CreateDbContext();
        dbContext.Notifications.Add(new InfrastructureNotification
        {
            Id = 9,
            UserId = 7,
            IsRead = false,
            IsDeleted = false,
            Type = NotificationType.Donation
        });
        await dbContext.SaveChangesAsync();
        var notificationService = new NotificationService(dbContext, Mock.Of<IFirebaseNotificationProvider>());

        var response = await notificationService.DeleteNotification(new DeleteNotificationRequestDto { UserId = 7, NotificationId = 9 });

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Data);
        Assert.Equal(9, response.Data!.NotificationId);
        Assert.True((await dbContext.Notifications.FindAsync(9))!.IsDeleted);
    }

    [Fact]
    public async Task SendNotificationAndStore_ThrowsOperationCanceledException_WhenCanceled()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var notificationService = new NotificationService(dbContext, Mock.Of<IFirebaseNotificationProvider>());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        Task Act() => notificationService.SendNotificationAndStore(
            new CreateNotificationRequestDto { UserId = 1, NotificationType = "donation", Message = "Test" },
            cts.Token);

        // Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Act);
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
}
