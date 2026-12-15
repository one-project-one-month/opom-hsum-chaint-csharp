using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Configuration;
using HsumChaint.Domain.Features.Auth;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Domain.Features.Auth.Services;
using HsumChaint.Shared;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using InfrastructureUser = HsumChaint.Database.Models.User;

namespace HsumChaint.Tests;

/// <summary>
/// Unit tests verifying <see cref="OtpService"/> delivery strategy resolution, validation, failure rollback, and user association.
/// </summary>
public class OtpServiceStrategyTests
{
    [Fact]
    public async Task Request_DispatchesThroughMatchingChannelStrategy_AndPersistsHashedOtp()
    {
        // Arrange
        await using var db = CreateDbContext();
        var strategy = new StubDeliveryStrategy(OtpChannels.Email);
        var otpService = CreateOtpService(db, [strategy]);

        // Act
        var result = await otpService.Request(new RequestOtpDto
        {
            Destination = "monk@example.com",
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail
        });

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("OTP has been sent.", result.Message);
        Assert.Equal(1, strategy.SendCount);
        Assert.Equal("monk@example.com", strategy.LastDestination);
        Assert.Equal(OtpPurposes.VerifyEmail, strategy.LastPurpose);
        Assert.NotNull(strategy.LastCode);
        Assert.Equal(6, strategy.LastCode!.Length);

        var savedOtp = await db.OtpCodes.SingleAsync();
        Assert.Equal("monk@example.com", savedOtp.Destination);
        Assert.Equal(OtpChannels.Email, savedOtp.Channel);
        Assert.NotEqual(strategy.LastCode, savedOtp.CodeHash);
        Assert.Null(savedOtp.RevokedAt);
    }

    [Fact]
    public async Task Request_RejectsInvalidDestination_UsingStrategyValidation()
    {
        // Arrange
        await using var db = CreateDbContext();
        var strategy = new StubDeliveryStrategy(OtpChannels.Email, isDestinationValid: false);
        var otpService = CreateOtpService(db, [strategy]);

        // Act
        var result = await otpService.Request(new RequestOtpDto
        {
            Destination = "not-an-email",
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail
        });

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Equal("Invalid OTP request.", result.Message);
        Assert.Equal(0, strategy.SendCount);
        Assert.Empty(db.OtpCodes);
    }

    [Fact]
    public async Task Request_RejectsUnsupportedChannel_WhenNoMatchingStrategyRegistered()
    {
        // Arrange
        await using var db = CreateDbContext();
        var strategy = new StubDeliveryStrategy(OtpChannels.Email);
        var otpService = CreateOtpService(db, [strategy]);

        // Act
        var result = await otpService.Request(new RequestOtpDto
        {
            Destination = "+959123456789",
            Channel = OtpChannels.Phone,
            Purpose = OtpPurposes.VerifyPhone
        });

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Equal("Invalid OTP request.", result.Message);
        Assert.Equal(0, strategy.SendCount);
        Assert.Empty(db.OtpCodes);
    }

    [Fact]
    public async Task Request_RevokesPersistedOtp_WhenDeliveryStrategyThrows()
    {
        // Arrange
        await using var db = CreateDbContext();
        var strategy = new StubDeliveryStrategy(OtpChannels.Email, throwOnSend: true);
        var otpService = CreateOtpService(db, [strategy]);

        // Act
        var result = await otpService.Request(new RequestOtpDto
        {
            Destination = "fail@example.com",
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail
        });

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Equal("Unable to send OTP.", result.Message);

        var savedOtp = await db.OtpCodes.SingleAsync();
        Assert.NotNull(savedOtp.RevokedAt);
    }

    [Fact]
    public async Task Verify_DoesNotIncrementFailedAttempts_WhenCodeIsMissingOrShort()
    {
        // Arrange
        await using var db = CreateDbContext();
        var strategy = new StubDeliveryStrategy(OtpChannels.Email);
        var otpService = CreateOtpService(db, [strategy]);

        await otpService.Request(new RequestOtpDto
        {
            Destination = "guard@example.com",
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail
        });

        // Act
        var emptyResult = await otpService.Verify(new VerifyOtpDto
        {
            Destination = "guard@example.com",
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail,
            Code = ""
        });
        var shortResult = await otpService.Verify(new VerifyOtpDto
        {
            Destination = "guard@example.com",
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail,
            Code = "123"
        });

        // Assert
        Assert.False(emptyResult.IsSuccess);
        Assert.Equal("Invalid or expired OTP.", emptyResult.Message);
        Assert.False(shortResult.IsSuccess);
        Assert.Equal("Invalid or expired OTP.", shortResult.Message);

        var savedOtp = await db.OtpCodes.SingleAsync();
        Assert.Equal(0, savedOtp.FailedAttemptCount);
        Assert.Null(savedOtp.RevokedAt);
        Assert.False(savedOtp.IsUsed);
    }

    [Fact]
    public async Task AttachUserAsync_LinksUserIdWhenUnset_AndPreservesExistingUserId()
    {
        // Arrange
        await using var db = CreateDbContext();
        var user1 = new InfrastructureUser
        {
            Id = 701,
            Name = "First User",
            Email = "first@example.com",
            PhoneNumber = "0910000701",
            Password = "Hash",
            RoleId = 3,
            IsDeleted = false
        };
        db.Users.Add(user1);
        var otp = new OtpCode
        {
            Id = 7001,
            UserId = null,
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail,
            Destination = user1.Email,
            CodeHash = "hash",
            ExpiresAt = DateTime.UtcNow.AddMinutes(5),
            MaxAttemptCount = 5,
            CreatedAt = DateTime.UtcNow
        };
        db.OtpCodes.Add(otp);
        await db.SaveChangesAsync();

        var otpService = CreateOtpService(db, [new StubDeliveryStrategy(OtpChannels.Email)]);

        // Act
        var firstAttach = await otpService.AttachUserAsync(otp.Id, user1.Id);
        var secondAttach = await otpService.AttachUserAsync(otp.Id, 999);

        // Assert
        Assert.True(firstAttach.IsSuccess);
        Assert.True(secondAttach.IsSuccess);

        var updatedOtp = await db.OtpCodes.FindAsync(otp.Id);
        Assert.NotNull(updatedOtp);
        Assert.Equal(user1.Id, updatedOtp!.UserId);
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

    private static OtpService CreateOtpService(AppDbContext db, IEnumerable<IOtpDeliveryStrategy> strategies)
    {
        return new OtpService(
            db,
            new StubLoginModeService(),
            strategies,
            new PasswordHasher<OtpCode>(),
            Options.Create(new OtpOptions()),
            new NoOpMediator());
    }

    private sealed class StubDeliveryStrategy : IOtpDeliveryStrategy
    {
        private readonly bool _isDestinationValid;
        private readonly bool _throwOnSend;

        public StubDeliveryStrategy(string channel, bool isDestinationValid = true, bool throwOnSend = false)
        {
            Channel = channel;
            _isDestinationValid = isDestinationValid;
            _throwOnSend = throwOnSend;
        }

        public string Channel { get; }
        public int SendCount { get; private set; }
        public string? LastDestination { get; private set; }
        public string? LastCode { get; private set; }
        public string? LastPurpose { get; private set; }

        public bool IsDestinationValid(string destination) => _isDestinationValid;

        public Task SendOtpAsync(string destination, string otp, DateTime expiresAt, string purpose, CancellationToken cancellationToken = default)
        {
            if (_throwOnSend)
            {
                throw new InvalidOperationException("Simulated SMTP failure.");
            }

            SendCount++;
            LastDestination = destination;
            LastCode = otp;
            LastPurpose = purpose;
            return Task.CompletedTask;
        }
    }

    private sealed class StubLoginModeService : ILoginModeService
    {
        public Task<Result<LoginMode>> GetActiveMode(CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<LoginMode>.Success(new LoginMode
            {
                Code = LoginModeCodes.PhoneOrEmail,
                IsActive = true,
                RequireEmailVerification = true
            }));

        public Task<Result<IReadOnlyList<LoginModeDto>>> GetAllModes(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result> UpdateActiveMode(int adminUserId, UpdateLoginModeRequestDto request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class NoOpMediator : IMediator
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
