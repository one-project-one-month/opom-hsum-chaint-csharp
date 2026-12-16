using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using HsumChaint.API.Features.Auth.Controllers;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Configuration;
using HsumChaint.Domain.Features.Auth;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Domain.Features.Auth.Services;
using HsumChaint.Domain.Features.Auth.Validation;
using HsumChaint.Domain.Features.RolePermission.Services;
using HsumChaint.Shared;
using HsumChaint.Shared.Configuration;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using InfrastructureUser = HsumChaint.Database.Models.User;

namespace HsumChaint.Tests;

/// <summary>
/// Architectural boundary, controller delegation, and end-to-end authentication OTP flow tests.
/// </summary>
public class AuthOtpEndpointTests
{
    [Fact]
    public void AuthController_DoesNotDependOnIOtpService()
    {
        // Arrange
        var constructors = typeof(AuthController).GetConstructors();

        // Act
        var parameterTypes = constructors.SelectMany(c => c.GetParameters()).Select(p => p.ParameterType).ToList();

        // Assert
        Assert.DoesNotContain(typeof(IOtpService), parameterTypes);
        Assert.Contains(typeof(IAuthService), parameterTypes);
    }

    [Fact]
    public void AuthService_DoesNotDependOnOtpPasswordHasher()
    {
        // Arrange
        var constructors = typeof(AuthService).GetConstructors();

        // Act
        var parameterTypes = constructors.SelectMany(c => c.GetParameters()).Select(p => p.ParameterType).ToList();

        // Assert
        Assert.DoesNotContain(typeof(IPasswordHasher<OtpCode>), parameterTypes);
        Assert.Contains(typeof(IOtpService), parameterTypes);
    }

    [Fact]
    public void PublicOtpRequestDto_ExposesOnlyDestinationProperty()
    {
        // Arrange
        var dtoType = typeof(PublicOtpRequestDto);

        // Act
        var propertyNames = dtoType.GetProperties().Select(p => p.Name).ToArray();

        // Assert
        Assert.Single(propertyNames);
        Assert.Equal(nameof(PublicOtpRequestDto.Destination), propertyNames[0]);
    }

    [Fact]
    public async Task AuthController_RequestRegisterOtp_DelegatesExclusivelyToAuthService()
    {
        // Arrange
        var authServiceMock = new Mock<IAuthService>();
        var loginModeServiceMock = new Mock<ILoginModeService>();
        var expectedResponse = Result<OtpResponseDto>.Success(new OtpResponseDto(DateTime.UtcNow.AddMinutes(5), 60), "OTP has been sent.");
        var request = new PublicOtpRequestDto("register@example.com");

        authServiceMock
            .Setup(s => s.RequestRegisterOtp(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedResponse);

        var controller = new AuthController(authServiceMock.Object, loginModeServiceMock.Object);

        // Act
        var actionResult = await controller.RequestRegisterOtp(request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(actionResult);
        Assert.Equal(expectedResponse, okResult.Value);
        authServiceMock.Verify(s => s.RequestRegisterOtp(request, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task AuthController_ForgotPassword_DelegatesExclusivelyToAuthService()
    {
        // Arrange
        var authServiceMock = new Mock<IAuthService>();
        var loginModeServiceMock = new Mock<ILoginModeService>();
        var expectedResponse = Result<OtpResponseDto>.Success(new OtpResponseDto(DateTime.UtcNow.AddMinutes(5), 60), "OTP has been sent.");
        var request = new PublicOtpRequestDto("forgot@example.com");

        authServiceMock
            .Setup(s => s.ForgotPassword(request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedResponse);

        var controller = new AuthController(authServiceMock.Object, loginModeServiceMock.Object);

        // Act
        var actionResult = await controller.ForgotPassword(request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(actionResult);
        Assert.Equal(expectedResponse, okResult.Value);
        authServiceMock.Verify(s => s.ForgotPassword(request, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task AuthController_RequestChangePasswordOtp_DelegatesToAuthService_AndRejectsUnauthenticated()
    {
        // Arrange
        var authServiceMock = new Mock<IAuthService>();
        var loginModeServiceMock = new Mock<ILoginModeService>();
        var expectedResponse = Result<OtpResponseDto>.Success(new OtpResponseDto(DateTime.UtcNow.AddMinutes(5), 60), "OTP has been sent.");

        authServiceMock
            .Setup(s => s.RequestChangePasswordOtp(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedResponse);

        var controller = new AuthController(authServiceMock.Object, loginModeServiceMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };

        // Act (Unauthenticated)
        var unauthorizedResult = await controller.RequestChangePasswordOtp(CancellationToken.None);

        // Assert (Unauthenticated)
        Assert.IsType<UnauthorizedResult>(unauthorizedResult);
        authServiceMock.Verify(s => s.RequestChangePasswordOtp(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);

        // Arrange (Authenticated)
        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "TestAuth"));

        // Act (Authenticated)
        var okActionResult = await controller.RequestChangePasswordOtp(CancellationToken.None);

        // Assert (Authenticated)
        var okResult = Assert.IsType<OkObjectResult>(okActionResult);
        Assert.Equal(expectedResponse, okResult.Value);
        authServiceMock.Verify(s => s.RequestChangePasswordOtp(42, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task AuthService_RegisterOtpFlow_EndToEnd_VerifiesAndLinksUserViaOtpService()
    {
        // Arrange
        await using var db = CreateDbContext();
        var emailSender = new CapturingEmailSender();
        var authService = CreateAuthService(db, emailSender);

        // Act
        var requestOtpResult = await authService.RequestRegisterOtp(new PublicOtpRequestDto("newdonor@example.com"));
        var registerResult = await authService.RegisterDonor(new RegisterDonorRequestDto
        {
            Name = "New Donor",
            Email = "newdonor@example.com",
            PhoneNumber = "0912345678",
            Password = "Password123!",
            Otp = emailSender.LastOtp!
        });

        // Assert
        Assert.True(requestOtpResult.IsSuccess);
        Assert.True(registerResult.IsSuccess);
        var createdUser = await db.Users.SingleAsync(u => u.Email == "newdonor@example.com");
        var consumedOtp = await db.OtpCodes.SingleAsync(o => o.Destination == "newdonor@example.com");
        Assert.True(consumedOtp.IsUsed);
        Assert.NotNull(consumedOtp.UsedAt);
        Assert.Equal(createdUser.Id, consumedOtp.UserId);
    }

    [Fact]
    public async Task AuthService_ForgotAndResetPassword_EndToEnd_EnforcesAttemptsAndRevokesTokens()
    {
        // Arrange
        await using var db = CreateDbContext();
        var userHasher = new PasswordHasher<InfrastructureUser>();
        var user = new InfrastructureUser
        {
            Id = 801,
            Name = "Reset User",
            Email = "resetuser@example.com",
            PhoneNumber = "0910000801",
            RoleId = 3,
            EmailVerifiedAt = DateTime.UtcNow,
            IsDeleted = false
        };
        user.Password = userHasher.HashPassword(user, "OldPassword123!");
        db.Users.Add(user);
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = 81,
            UserId = user.Id,
            TokenHash = "active-token-hash",
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var emailSender = new CapturingEmailSender();
        var authService = CreateAuthService(db, emailSender, maxAttempts: 2);

        // Act
        var forgotResult = await authService.ForgotPassword(new PublicOtpRequestDto(user.Email));
        var wrongAttempt1 = await authService.ResetPassword(new ResetPasswordRequestDto(user.Email, "000000", "NewPassword123!"));
        var wrongAttempt2 = await authService.ResetPassword(new ResetPasswordRequestDto(user.Email, "111111", "NewPassword123!"));
        var attemptAfterRevoke = await authService.ResetPassword(new ResetPasswordRequestDto(user.Email, emailSender.LastOtp!, "NewPassword123!"));

        // Assert (Revoked after max attempts)
        Assert.True(forgotResult.IsSuccess);
        Assert.False(wrongAttempt1.IsSuccess);
        Assert.False(wrongAttempt2.IsSuccess);
        Assert.False(attemptAfterRevoke.IsSuccess);

        var revokedOtp = await db.OtpCodes.SingleAsync();
        Assert.Equal(2, revokedOtp.FailedAttemptCount);
        Assert.NotNull(revokedOtp.RevokedAt);

        // Arrange (Bypass cooldown to issue fresh OTP)
        revokedOtp.CreatedAt = DateTime.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync();

        // Act (Issue new OTP and reset)
        var secondForgot = await authService.ForgotPassword(new PublicOtpRequestDto(user.Email));
        var validReset = await authService.ResetPassword(new ResetPasswordRequestDto(user.Email, emailSender.LastOtp!, "NewPassword123!"));

        // Assert
        Assert.True(secondForgot.IsSuccess);
        Assert.True(validReset.IsSuccess);
        var updatedUser = await db.Users.FindAsync(user.Id);
        Assert.Equal(PasswordVerificationResult.Success, userHasher.VerifyHashedPassword(updatedUser!, updatedUser!.Password, "NewPassword123!"));
        var token = await db.RefreshTokens.FindAsync(81);
        Assert.NotNull(token!.RevokedAt);
    }

    [Fact]
    public async Task AuthService_ChangePasswordFlow_EndToEnd_PreservesOtpOnWrongCurrentPassword_ThenSucceeds()
    {
        // Arrange
        await using var db = CreateDbContext();
        var userHasher = new PasswordHasher<InfrastructureUser>();
        var user = new InfrastructureUser
        {
            Id = 802,
            Name = "ChangePw User",
            Email = "changepw-e2e@example.com",
            PhoneNumber = "0910000802",
            RoleId = 3,
            EmailVerifiedAt = DateTime.UtcNow,
            IsDeleted = false
        };
        user.Password = userHasher.HashPassword(user, "CurrentPass123!");
        db.Users.Add(user);
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = 82,
            UserId = user.Id,
            TokenHash = "active-token-hash-2",
            ExpiresAt = DateTime.UtcNow.AddDays(7),
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var emailSender = new CapturingEmailSender();
        var authService = CreateAuthService(db, emailSender);

        // Act
        var requestOtp = await authService.RequestChangePasswordOtp(user.Id);
        var wrongCurrentPw = await authService.ChangePassword(
            user.Id,
            new ChangePasswordRequestDto("WrongPass123!", "UpdatedPass123!", emailSender.LastOtp!));

        // Assert (OTP untouched on wrong current password)
        Assert.True(requestOtp.IsSuccess);
        Assert.False(wrongCurrentPw.IsSuccess);
        Assert.Equal("Current password is incorrect.", wrongCurrentPw.Message);
        var otpBeforeSuccess = await db.OtpCodes.SingleAsync();
        Assert.Equal(0, otpBeforeSuccess.FailedAttemptCount);
        Assert.False(otpBeforeSuccess.IsUsed);

        // Act (Valid change password)
        var validChange = await authService.ChangePassword(
            user.Id,
            new ChangePasswordRequestDto("CurrentPass123!", "UpdatedPass123!", emailSender.LastOtp!));

        // Assert
        Assert.True(validChange.IsSuccess);
        var otpAfterSuccess = await db.OtpCodes.SingleAsync();
        Assert.True(otpAfterSuccess.IsUsed);
        var updatedUser = await db.Users.FindAsync(user.Id);
        Assert.Equal(PasswordVerificationResult.Success, userHasher.VerifyHashedPassword(updatedUser!, updatedUser!.Password, "UpdatedPass123!"));
        var token = await db.RefreshTokens.FindAsync(82);
        Assert.NotNull(token!.RevokedAt);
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

    private static AuthService CreateAuthService(AppDbContext db, CapturingEmailSender emailSender, int maxAttempts = 5)
    {
        var loginModeService = new StubLoginModeService();
        var otpService = new OtpService(
            db,
            loginModeService,
            [new EmailOtpDeliveryStrategy(emailSender)],
            new PasswordHasher<OtpCode>(),
            Options.Create(new OtpOptions { MaxAttempts = maxAttempts }),
            new NoOpMediator());

        return new AuthService(
            db,
            new PasswordHasher<InfrastructureUser>(),
            Options.Create(new JwtOptions
            {
                Key = "ThisisTheSuperSecureKeyForOPOMProjectCalledHsumChaintAndThisKeyNeedsToBeAtLeast64BytesBecuaseItUsesHmacSha512",
                Issuer = "TestIssuer",
                Audience = "TestAudience",
                TokenValidityMins = 30
            }),
            new RolePermissionService(db),
            loginModeService,
            otpService,
            new AuthValidationPolicy());
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public string? LastOtp { get; private set; }

        public Task SendOtpAsync(string email, string otp, DateTime expiresAt, string? purpose = null, CancellationToken cancellationToken = default)
        {
            LastOtp = otp;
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
