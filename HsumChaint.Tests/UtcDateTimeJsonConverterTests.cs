using System.Text.Json;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Donation.DTOs;
using HsumChaint.Domain.Features.Monastery.DTOs;
using HsumChaint.Domain.Features.User.DTOs;
using Xunit;

namespace HsumChaint.Tests;

public class UtcDateTimeJsonConverterTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    [Fact]
    public void UtcInstantDtos_WriteUnspecifiedTimesWithUtcMarker()
    {
        // Arrange
        var instant = new DateTime(2026, 11, 5, 6, 0, 0, DateTimeKind.Unspecified);
        var donation = new DonationDto
        {
            CreatedAt = instant,
            ReviewedAt = instant,
            PickupTime = instant,
            DropoffTime = instant,
            CompletedAt = instant
        };

        // Act
        using var donationJson = JsonDocument.Parse(JsonSerializer.Serialize(donation, Options));
        using var refreshJson = JsonDocument.Parse(JsonSerializer.Serialize(new GenerateRefreshTokenDto { ExpiresAt = instant }, Options));
        using var otpJson = JsonDocument.Parse(JsonSerializer.Serialize(new OtpResponseDto(instant, 30), Options));
        using var invitationResponseJson = JsonDocument.Parse(JsonSerializer.Serialize(new InvitationResponseDto { CreatedAt = instant }, Options));
        using var invitationJson = JsonDocument.Parse(JsonSerializer.Serialize(new InvitationDto { CreatedAt = instant }, Options));
        using var notificationJson = JsonDocument.Parse(JsonSerializer.Serialize(new NotificationDto { CreatedAt = instant }, Options));

        // Assert
        Assert.EndsWith("Z", donationJson.RootElement.GetProperty("createdAt").GetString());
        Assert.EndsWith("Z", donationJson.RootElement.GetProperty("reviewedAt").GetString());
        Assert.EndsWith("Z", donationJson.RootElement.GetProperty("pickupTime").GetString());
        Assert.EndsWith("Z", donationJson.RootElement.GetProperty("dropoffTime").GetString());
        Assert.EndsWith("Z", donationJson.RootElement.GetProperty("completedAt").GetString());
        Assert.EndsWith("Z", refreshJson.RootElement.GetProperty("expiresAt").GetString());
        Assert.EndsWith("Z", otpJson.RootElement.GetProperty("expiresAt").GetString());
        Assert.EndsWith("Z", invitationResponseJson.RootElement.GetProperty("createdAt").GetString());
        Assert.EndsWith("Z", invitationJson.RootElement.GetProperty("createdAt").GetString());
        Assert.EndsWith("Z", notificationJson.RootElement.GetProperty("createdAt").GetString());
    }

    [Fact]
    public void UserSettingDto_ClockTimes_AreNotMarkedAsUtc()
    {
        // Arrange
        var clockTime = new DateTime(2026, 11, 5, 14, 0, 0, DateTimeKind.Unspecified);
        var settings = new UserSettingDto
        {
            UserId = 1,
            PickupNotificationTime = clockTime,
            DropoffNotificationTime = clockTime,
            PickupTime = clockTime,
            DropoffTime = clockTime
        };

        // Act
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(settings, Options));

        // Assert
        Assert.DoesNotContain("Z", json.RootElement.GetProperty("pickupNotificationTime").GetString());
        Assert.DoesNotContain("Z", json.RootElement.GetProperty("dropoffNotificationTime").GetString());
        Assert.DoesNotContain("Z", json.RootElement.GetProperty("pickupTime").GetString());
        Assert.DoesNotContain("Z", json.RootElement.GetProperty("dropoffTime").GetString());
    }
}
