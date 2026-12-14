using System;
using System.Linq;
using System.Threading.Tasks;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.Providers;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Domain.Features.Auth.Services;
using HsumChaint.Domain.Features.Auth.Validation;
using HsumChaint.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace HsumChaint.Tests;

public sealed class LoginModeProviderTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void PhoneOnlyProvider_ValidateLoginIdentifier_EnforcesPhoneOnly(bool isEmail, bool expectedSuccess)
    {
        // Arrange
        var provider = new PhoneOnlyLoginModeProvider();

        // Act
        var result = provider.ValidateLoginIdentifier(isEmail);

        // Assert
        Assert.Equal(expectedSuccess, result.IsSuccess);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void EmailOnlyProvider_ValidateLoginIdentifier_EnforcesEmailOnly(bool isEmail, bool expectedSuccess)
    {
        // Arrange
        var provider = new EmailOnlyLoginModeProvider();

        // Act
        var result = provider.ValidateLoginIdentifier(isEmail);

        // Assert
        Assert.Equal(expectedSuccess, result.IsSuccess);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void PhoneOrEmailProvider_ValidateLoginIdentifier_AllowsBoth(bool isEmail, bool expectedSuccess)
    {
        // Arrange
        var provider = new PhoneOrEmailLoginModeProvider();

        // Act
        var result = provider.ValidateLoginIdentifier(isEmail);

        // Assert
        Assert.Equal(expectedSuccess, result.IsSuccess);
    }

    [Fact]
    public void Providers_ValidateRequiredContact_EnforceModeSpecificContactRules()
    {
        // Arrange
        var phoneOnly = new PhoneOnlyLoginModeProvider();
        var emailOnly = new EmailOnlyLoginModeProvider();
        var phoneOrEmail = new PhoneOrEmailLoginModeProvider();

        // Act
        var phoneOnlyWithEmail = phoneOnly.ValidateRequiredContact(null, "user@example.com");
        var phoneOnlyWithPhone = phoneOnly.ValidateRequiredContact("0912345678", null);
        var emailOnlyWithPhone = emailOnly.ValidateRequiredContact("0912345678", null);
        var emailOnlyWithEmail = emailOnly.ValidateRequiredContact(null, "user@example.com");
        var eitherWithNone = phoneOrEmail.ValidateRequiredContact(null, null);
        var eitherWithEmail = phoneOrEmail.ValidateRequiredContact(null, "user@example.com");

        // Assert
        Assert.True(phoneOnlyWithEmail.IsFailure);
        Assert.True(phoneOnlyWithPhone.IsSuccess);
        Assert.True(emailOnlyWithPhone.IsFailure);
        Assert.True(emailOnlyWithEmail.IsSuccess);
        Assert.True(eitherWithNone.IsFailure);
        Assert.True(eitherWithEmail.IsSuccess);
    }

    [Fact]
    public async Task LoginModeService_GetActiveMode_ReturnsEmailOnlyWhenNoActiveModeInStorage()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var service = new LoginModeService(dbContext, LoginModeResolver.CreateDefault());

        // Act
        var result = await service.GetActiveMode();

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal(LoginModeCodes.EmailOnly, result.Data!.Code);
        Assert.True(result.Data.IsActive);
    }

    [Fact]
    public async Task LoginModeService_GetAllModes_MarksEmailOnlyActiveWhenStorageIsEmpty()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var service = new LoginModeService(dbContext, LoginModeResolver.CreateDefault());

        // Act
        var result = await service.GetAllModes();

        // Assert
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        var emailOnly = result.Data!.Single(x => x.Code == LoginModeCodes.EmailOnly);
        var phoneOnly = result.Data!.Single(x => x.Code == LoginModeCodes.PhoneOnly);
        Assert.True(emailOnly.IsActive);
        Assert.False(phoneOnly.IsActive);
    }

    [Fact]
    public async Task LoginModeService_UpdateActiveMode_NormalizesCodeAndSwitchesActiveMode()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        dbContext.LoginModes.AddRange(
            new LoginMode { Id = 1, Code = LoginModeCodes.PhoneOnly, DisplayName = "Phone only", IsActive = false },
            new LoginMode { Id = 2, Code = LoginModeCodes.EmailOnly, DisplayName = "Email only", IsActive = true },
            new LoginMode { Id = 3, Code = LoginModeCodes.PhoneOrEmail, DisplayName = "Phone or email", IsActive = false });
        await dbContext.SaveChangesAsync();
        var service = new LoginModeService(dbContext, LoginModeResolver.CreateDefault());

        // Act
        var updateResult = await service.UpdateActiveMode(
            adminUserId: 10,
            new UpdateLoginModeRequestDto
            {
                Code = "  phone_or_email ",
                RequirePhoneVerification = false,
                RequireEmailVerification = true
            });
        var activeResult = await service.GetActiveMode();

        // Assert
        Assert.True(updateResult.IsSuccess);
        Assert.True(activeResult.IsSuccess);
        Assert.Equal(LoginModeCodes.PhoneOrEmail, activeResult.Data!.Code);
        Assert.True(activeResult.Data.RequireEmailVerification);
        Assert.Equal(10, activeResult.Data.UpdatedById);
    }

    [Fact]
    public async Task LoginModeService_UpdateActiveMode_RejectsUnsupportedPhoneVerificationAndUnknownCodes()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        dbContext.LoginModes.Add(
            new LoginMode { Id = 2, Code = LoginModeCodes.EmailOnly, DisplayName = "Email only", IsActive = true });
        await dbContext.SaveChangesAsync();
        var service = new LoginModeService(dbContext, LoginModeResolver.CreateDefault());

        // Act
        var phoneVerifyResult = await service.UpdateActiveMode(
            1,
            new UpdateLoginModeRequestDto { Code = LoginModeCodes.EmailOnly, RequirePhoneVerification = true });
        var unknownCodeResult = await service.UpdateActiveMode(
            1,
            new UpdateLoginModeRequestDto { Code = "BIOMETRIC_ONLY" });

        // Assert
        Assert.True(phoneVerifyResult.IsFailure);
        Assert.Equal("Phone verification is not available yet.", phoneVerifyResult.Message);
        Assert.True(unknownCodeResult.IsFailure);
        Assert.Equal("Invalid login mode code.", unknownCodeResult.Message);
    }

    [Fact]
    public void Resolver_SupportsCustomProviderRegistrationAndFailsOnUnknownCode()
    {
        // Arrange
        var resolver = new LoginModeResolver([
            new EmailOnlyLoginModeProvider(),
            new CustomBiometricProvider()
        ]);
        var policy = new AuthValidationPolicy(resolver);
        var unknownMode = new LoginModeDto("UNKNOWN_MODE", "Unknown", true, false, false);

        // Act
        var customResult = resolver.Resolve(" biometric_only ");
        var unknownResult = resolver.Resolve("UNKNOWN_MODE");
        var emptyResult = resolver.Resolve("   ");
        var loginValidation = policy.ValidateLogin(
            new LoginRequestDto { Identifier = "user@example.com", Password = "Password1!" },
            unknownMode,
            out _,
            out _,
            out _);

        // Assert
        Assert.True(customResult.IsSuccess);
        Assert.Equal("BIOMETRIC_ONLY", customResult.Data!.Code);
        Assert.True(unknownResult.IsFailure);
        Assert.Equal("Invalid login mode code.", unknownResult.Message);
        Assert.True(emptyResult.IsFailure);
        Assert.Equal("Login mode code is required.", emptyResult.Message);
        Assert.True(loginValidation.IsFailure);
        Assert.Equal("Invalid login mode code.", loginValidation.Message);
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new AppDbContext(options);
    }

    private sealed class CustomBiometricProvider : ILoginModeProvider
    {
        public string Code => "BIOMETRIC_ONLY";
        public string DisplayName => "Biometric only";
        public Result ValidateLoginIdentifier(bool isEmail) => Result.Success();
        public Result ValidateRequiredContact(string? phoneNumber, string? email) => Result.Success();
        public Result ValidateConfigurationUpdate(UpdateLoginModeRequestDto request) => Result.Success();
    }
}
