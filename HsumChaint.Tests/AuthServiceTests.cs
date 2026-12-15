using HsumChaint.Domain.Features.RolePermission.Services;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.Services;
using HsumChaint.Domain.Features.Auth.Validation;
using HsumChaint.Shared.Authorization;
using HsumChaint.Shared.CommonEnum;
using HsumChaint.Shared.Configuration;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using InfrastructureUser = HsumChaint.Database.Models.User;

namespace HsumChaint.Tests;

public class AuthServiceTests
{
    [Fact]
    public async Task LoginAndRefresh_LoadActivePermissionClaimsFromDatabase()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("09100000002", "Passw0rd!");
        user.RoleId = 1;
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var login = await service.Login(new() { PhoneNumber = user.PhoneNumber, Password = "Passw0rd!" });
        Assert.True(login.IsSuccess);
        Assert.Equal("Admin", login.Data!.RoleName);
        Assert.Equal(HsumChaint.Shared.Authorization.Permissions.All.OrderBy(p => p), login.Data.Permissions);
        var jwt = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(login.Data.AccessToken);
        Assert.Equal(login.Data.Permissions, jwt.Claims.Where(c => c.Type == "permission").Select(c => c.Value));
        Assert.Contains(jwt.Claims, c => c.Type == System.Security.Claims.ClaimTypes.Role && c.Value == "Admin");
        Assert.Contains(jwt.Claims, c => c.Type == System.Security.Claims.ClaimTypes.NameIdentifier && c.Value == user.Id.ToString());

        db.RolePermissions.First(rp => rp.RoleId == 1 && rp.PermissionId == 1).IsDeleted = true;
        db.Permissions.Find(2)!.IsDeleted = true;
        await db.SaveChangesAsync();
        var refreshed = await service.RefreshTokens(new() { UserId = user.Id, RefreshToken = login.Data.RefreshToken });
        Assert.True(refreshed.IsSuccess);
        Assert.Equal(HsumChaint.Shared.Authorization.Permissions.All.Count - 2, refreshed.Data!.Permissions.Count);
        Assert.DoesNotContain("Roles.View", refreshed.Data.Permissions);
        Assert.DoesNotContain("Roles.Manage", refreshed.Data.Permissions);
        jwt = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(refreshed.Data.AccessToken);
        Assert.Equal(refreshed.Data.Permissions, jwt.Claims.Where(c => c.Type == "permission").Select(c => c.Value));
    }

    [Fact]
    public async Task RegisterMonk_RequiresMonasteryDetails_AndCreatesMonkProfile()
    {
        // Arrange
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var missingMonasteryRequest = new RegisterMonkRequestDto
        {
            Name = "Monk",
            PhoneNumber = "091",
            Password = "Passw0rd!",
            MonasteryName = "",
            MonasteryAddress = ""
        };

        // Act
        var failedResult = await service.RegisterMonk(missingMonasteryRequest);

        // Assert
        Assert.False(failedResult.IsSuccess);
        Assert.Equal("Monastery Name is required.", failedResult.Message);
        Assert.Empty(db.Users);

        // Arrange
        var validRequest = new RegisterMonkRequestDto
        {
            Name = "Monk",
            PhoneNumber = "091",
            Password = "Passw0rd!",
            MonasteryName = "Mahagandhayon",
            MonasteryAddress = "Amarapura"
        };

        // Act
        var successResult = await service.RegisterMonk(validRequest);

        // Assert
        Assert.True(successResult.IsSuccess);
        Assert.Equal(SystemRoles.MonkId, db.Users.Single().RoleId);
        var profile = db.MonkProfiles.Single();
        Assert.Equal(db.Users.Single().Id, profile.UserId);
        Assert.Equal("Mahagandhayon", profile.MonasteryName);
        Assert.Equal("Amarapura", profile.MonasteryAddress);
        Assert.Equal("Passw0rd!", validRequest.Password);
    }

    [Fact]
    public async Task AdminCreateUser_ValidatesRole_AndCreatesAdminDonorAndMonkAccounts()
    {
        // Arrange
        await using var db = CreateDbContext();
        var service = CreateService(db);

        // Act & Assert — invalid role
        var invalidRoleResult = await service.AdminCreateUser(new AdminCreateUserRequestDto
        {
            Name = "Invalid Role User",
            PhoneNumber = "09100001001",
            Password = "Passw0rd!",
            RoleId = 999
        });
        Assert.False(invalidRoleResult.IsSuccess);
        Assert.Equal("Role not found.", invalidRoleResult.Message);

        // Act & Assert — Admin creation (no monastery required)
        var adminResult = await service.AdminCreateUser(new AdminCreateUserRequestDto
        {
            Name = "Second Admin",
            PhoneNumber = "09100001002",
            Password = "Passw0rd!",
            RoleId = SystemRoles.AdminId
        });
        Assert.True(adminResult.IsSuccess);
        Assert.Equal(SystemRoles.AdminId, adminResult.Data!.RoleId);

        // Act & Assert — Donor creation (no monastery required)
        var donorResult = await service.AdminCreateUser(new AdminCreateUserRequestDto
        {
            Name = "Admin Created Donor",
            PhoneNumber = "09100001003",
            Password = "Passw0rd!",
            RoleId = SystemRoles.DonorId
        });
        Assert.True(donorResult.IsSuccess);
        Assert.Equal(SystemRoles.DonorId, donorResult.Data!.RoleId);

        // Act & Assert — Monk creation requires monastery details
        var monkMissingDetails = await service.AdminCreateUser(new AdminCreateUserRequestDto
        {
            Name = "Incomplete Monk",
            PhoneNumber = "09100001004",
            Password = "Passw0rd!",
            RoleId = SystemRoles.MonkId
        });
        Assert.False(monkMissingDetails.IsSuccess);
        Assert.Equal("Monastery Name is required.", monkMissingDetails.Message);

        // Act & Assert — Monk creation with monastery details succeeds and creates MonkProfile
        var monkResult = await service.AdminCreateUser(new AdminCreateUserRequestDto
        {
            Name = "Admin Created Monk",
            PhoneNumber = "09100001004",
            Password = "Passw0rd!",
            RoleId = SystemRoles.MonkId,
            MonasteryName = "Shwe Taung Gon",
            MonasteryAddress = "Yangon"
        });
        Assert.True(monkResult.IsSuccess);
        Assert.Equal(SystemRoles.MonkId, monkResult.Data!.RoleId);
        var createdProfile = await db.MonkProfiles.FirstOrDefaultAsync(p => p.UserId == monkResult.Data.ID);
        Assert.NotNull(createdProfile);
        Assert.Equal("Shwe Taung Gon", createdProfile!.MonasteryName);
        Assert.Equal("Yangon", createdProfile.MonasteryAddress);

        // Act & Assert — duplicate identifier rejected
        var duplicateResult = await service.AdminCreateUser(new AdminCreateUserRequestDto
        {
            Name = "Duplicate Donor",
            PhoneNumber = "09100001003",
            Password = "Passw0rd!",
            RoleId = SystemRoles.DonorId
        });
        Assert.False(duplicateResult.IsSuccess);
        Assert.Equal("A user with this information already exists.", duplicateResult.Message);
    }

    [Fact]
    public void AuthValidationPolicy_ValidateMonkRegister_EnforcesMonasteryFieldsAndNormalizes()
    {
        // Arrange
        var policy = new AuthValidationPolicy();
        var phoneOrEmailMode = new LoginModeDto(LoginModeCodes.PhoneOrEmail, "Phone or Email", true, false, false);
        var request = new RegisterMonkRequestDto
        {
            Name = "  U Pandita  ",
            Email = "  MONK@Example.COM ",
            Password = "Password123!",
            MonasteryName = "  Panditarama  ",
            MonasteryAddress = "  Yangon  "
        };

        // Act
        var result = policy.ValidateMonkRegister(request, phoneOrEmailMode);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("U Pandita", request.Name);
        Assert.Equal("monk@example.com", request.Email);
        Assert.Equal("Panditarama", request.MonasteryName);
        Assert.Equal("Yangon", request.MonasteryAddress);

        // Arrange — missing MonasteryAddress
        var missingAddress = new RegisterMonkRequestDto
        {
            Name = "U Pandita",
            PhoneNumber = "0912345678",
            Password = "Password123!",
            MonasteryName = "Panditarama",
            MonasteryAddress = "   "
        };

        // Act
        var missingAddressResult = policy.ValidateMonkRegister(missingAddress, phoneOrEmailMode);

        // Assert
        Assert.False(missingAddressResult.IsSuccess);
        Assert.Equal("Monastery Address is required.", missingAddressResult.Message);
    }

    [Fact]
    public void AuthValidationPolicy_ValidateDonorRegister_EnforcesActiveLoginModeAndFormats()
    {
        // Arrange
        var policy = new AuthValidationPolicy();
        var emailOnlyMode = new LoginModeDto(LoginModeCodes.EmailOnly, "Email Only", true, false, true);
        var phoneOnlyRequest = new RegisterDonorRequestDto
        {
            Name = "Donor",
            PhoneNumber = "0912345678",
            Password = "Password123!"
        };

        // Act
        var modeFailure = policy.ValidateDonorRegister(phoneOnlyRequest, emailOnlyMode);

        // Assert
        Assert.False(modeFailure.IsSuccess);
        Assert.Equal("The active login mode requires a valid phone number or email address.", modeFailure.Message);

        // Arrange — invalid email format
        var invalidEmailRequest = new RegisterDonorRequestDto
        {
            Name = "Donor",
            Email = "not-an-email",
            Password = "Password123!"
        };

        // Act
        var emailFailure = policy.ValidateDonorRegister(invalidEmailRequest, emailOnlyMode);

        // Assert
        Assert.False(emailFailure.IsSuccess);
        Assert.Equal("Email address is invalid.", emailFailure.Message);
    }

    [Fact]
    public void AuthValidationPolicy_ValidateAdminCreateUser_RequiresMonasteryOnlyForMonkRole()
    {
        // Arrange
        var policy = new AuthValidationPolicy();
        var phoneOnlyMode = new LoginModeDto(LoginModeCodes.PhoneOnly, "Phone Only", true, false, false);
        var donorRequest = new AdminCreateUserRequestDto
        {
            Name = "Donor",
            PhoneNumber = "0912345678",
            Password = "Password123!",
            RoleId = SystemRoles.DonorId
        };
        var monkWithoutMonastery = new AdminCreateUserRequestDto
        {
            Name = "Monk",
            PhoneNumber = "0912345678",
            Password = "Password123!",
            RoleId = SystemRoles.MonkId
        };

        // Act
        var donorResult = policy.ValidateAdminCreateUser(donorRequest, phoneOnlyMode);
        var monkResult = policy.ValidateAdminCreateUser(monkWithoutMonastery, phoneOnlyMode);

        // Assert
        Assert.True(donorResult.IsSuccess);
        Assert.False(monkResult.IsSuccess);
        Assert.Equal("Monastery Name is required.", monkResult.Message);
    }

    [Fact]
    public async Task LoginAndRefresh_RejectInactiveRole()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("091", "Passw0rd!");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = CreateService(db);
        var login = await service.Login(new() { PhoneNumber = "091", Password = "Passw0rd!" });
        db.Roles.Find(3)!.IsDeleted = true;
        await db.SaveChangesAsync();
        Assert.False((await service.Login(new() { PhoneNumber = "091", Password = "Passw0rd!" })).IsSuccess);
        Assert.False((await service.RefreshTokens(new() { UserId = user.Id, RefreshToken = login.Data!.RefreshToken })).IsSuccess);
    }

    [Fact]
    public async Task Register_CreatesUser_WhenPhoneNumberIsNew()
    {
        await using var dbContext = CreateDbContext();
        var authService = CreateService(dbContext);

        var response = await authService.RegisterDonor(new RegisterDonorRequestDto
        {
            Name = "Test User",
            PhoneNumber = "1234567890",
            Password = "Passw0rd!",
            Email = "test@hsumchaint.local"
        });

        Assert.True(response.IsSuccess);
        Assert.Equal("Register Successful", response.Message);
        Assert.NotNull(await dbContext.Users.FirstOrDefaultAsync(x => x.PhoneNumber == "1234567890"));
    }

    [Fact]
    public async Task Login_ReturnsAccessAndRefreshToken_WhenCredentialsAreValid()
    {
        await using var dbContext = CreateDbContext();
        var request = new LoginRequestDto
        {
            PhoneNumber = "1234567890",
            Password = "Passw0rd!"
        };

        dbContext.Users.Add(CreateUser(request.PhoneNumber!, request.Password!));
        await dbContext.SaveChangesAsync();
        var authService = CreateService(dbContext);

        var response = await authService.Login(request);

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Data);
        Assert.False(string.IsNullOrWhiteSpace(response.Data?.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(response.Data?.RefreshToken));
        Assert.Equal(3, response.Data!.RoleId);
        Assert.NotNull(await dbContext.RefreshTokens.FirstOrDefaultAsync(x => x.UserId == response.Data.ID));
    }

    [Fact]
    public async Task RefreshTokens_ReturnsNewTokens_WhenRefreshTokenIsValid()
    {
        await using var dbContext = CreateDbContext();
        var user = CreateUser("1234567890", "Passw0rd!");
        user.Id = 55;
        var currentRefreshToken = Guid.NewGuid().ToString("N");
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var hashedToken = Convert.ToHexString(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(currentRefreshToken)));

        dbContext.Users.Add(user);
        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            RefreshToken1 = hashedToken,
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        });
        await dbContext.SaveChangesAsync();
        var authService = CreateService(dbContext);

        var response = await authService.RefreshTokens(new RefreshTokenRequestDto
        {
            UserId = user.Id,
            RefreshToken = currentRefreshToken
        });

        Assert.True(response.IsSuccess);
        Assert.NotNull(response.Data);
        Assert.False(string.IsNullOrWhiteSpace(response.Data?.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(response.Data?.RefreshToken));
        Assert.Equal(user.Id, response.Data?.ID);
    }

    [Fact]
    public async Task RefreshTokens_RejectsRevokedRefreshToken()
    {
        await using var dbContext = CreateDbContext();
        var user = CreateUser("1234567890", "Passw0rd!");
        user.Id = 56;
        var currentRefreshToken = Guid.NewGuid().ToString("N");
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var hashedToken = Convert.ToHexString(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(currentRefreshToken)));

        dbContext.Users.Add(user);
        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            RefreshToken1 = hashedToken,
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            RevokedAt = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var authService = CreateService(dbContext);

        var response = await authService.RefreshTokens(new RefreshTokenRequestDto
        {
            UserId = user.Id,
            RefreshToken = currentRefreshToken
        });

        Assert.False(response.IsSuccess);
        Assert.Equal("Invalid or expired Refresh Token", response.Message);
    }

    [Fact]
    public async Task GenerateAndSaveRefreshToken_ClearsRevokedAt_WhenTokenReplaced()
    {
        await using var dbContext = CreateDbContext();
        var user = CreateUser("1234567890", "Passw0rd!");
        user.Id = 57;

        dbContext.Users.Add(user);
        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            RefreshToken1 = "old_hashed_token",
            ExpiresAt = DateTime.UtcNow.AddHours(1),
            RevokedAt = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync();
        var authService = CreateService(dbContext);

        var newRawToken = await authService.GenerateAndSaveRefreshToken(new() { UserId = user.Id });

        var tokenRecord = await dbContext.RefreshTokens.SingleAsync(r => r.UserId == user.Id);
        Assert.Null(tokenRecord.RevokedAt);
        Assert.NotEqual(newRawToken, tokenRecord.RefreshToken1);

        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var expectedHash = Convert.ToHexString(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(newRawToken)));
        Assert.Equal(expectedHash, tokenRecord.RefreshToken1);
    }

    [Fact]
    public async Task Register_RejectsMyanmarDigitsInPhoneNumber()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);

        var result = await service.RegisterDonor(new RegisterDonorRequestDto
        {
            Name = "Ko Ko",
            PhoneNumber = "၀၉၁၂၃၄၅၆၇၈",
            Password = "Password123!"
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("Phone number must contain English digits only.", result.Message);
    }

    [Fact]
    public async Task Register_RejectsBurmeseCharactersInPassword()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);

        var result = await service.RegisterDonor(new RegisterDonorRequestDto
        {
            Name = "Ko Ko",
            PhoneNumber = "0912345678",
            Password = "စကားဝှက်၁၂၃!"
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("Password must contain English characters and symbols only.", result.Message);
    }

    [Fact]
    public async Task Register_RejectsMyanmarDigitsInContactPhoneNumber()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);

        var result = await service.RegisterDonor(new RegisterDonorRequestDto
        {
            Name = "Ko Ko",
            PhoneNumber = "0912345678",
            ContactPhoneNumber = "၀၉၉၈၇၆၅၄၃၂",
            Password = "Password123!"
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("Contact phone number must contain English digits only.", result.Message);
    }

    [Fact]
    public async Task Register_AcceptsBurmeseNameAndEnglishCredentials()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);

        var result = await service.RegisterDonor(new RegisterDonorRequestDto
        {
            Name = "ဦးဉာဏ",
            PhoneNumber = "0912345678",
            Password = "Password123!"
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("Register Successful", result.Message);
    }

    [Fact]
    public async Task Login_RejectsMyanmarDigitsAndBurmesePassword()
    {
        await using var dbContext = CreateDbContext();
        var service = CreateService(dbContext);

        var phoneResult = await service.Login(new LoginRequestDto
        {
            PhoneNumber = "၀၉၁၂၃၄၅၆၇၈",
            Password = "Password123!"
        });
        Assert.False(phoneResult.IsSuccess);
        Assert.Equal("Phone number or password incorrect!", phoneResult.Message);

        var passwordResult = await service.Login(new LoginRequestDto
        {
            PhoneNumber = "0912345678",
            Password = "စကားဝှက်၁၂၃!"
        });
        Assert.False(passwordResult.IsSuccess);
        Assert.Equal("Phone number or password incorrect!", passwordResult.Message);
    }

    [Fact]
    public async Task Logout_WithValidUserId_RevokesActiveRefreshToken_AndBlocksFutureRefresh()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("09100000005", "Passw0rd!");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var login = await service.Login(new() { PhoneNumber = user.PhoneNumber, Password = "Passw0rd!" });
        Assert.True(login.IsSuccess);
        Assert.NotNull(login.Data?.RefreshToken);

        var tokenBefore = await db.RefreshTokens.FirstOrDefaultAsync(r => r.UserId == user.Id);
        Assert.NotNull(tokenBefore);
        Assert.Null(tokenBefore.RevokedAt);

        var logoutResult = await service.Logout(user.Id, null);
        Assert.True(logoutResult.IsSuccess);
        Assert.Equal("Logged out successfully.", logoutResult.Message);

        var tokenAfter = await db.RefreshTokens.FirstOrDefaultAsync(r => r.UserId == user.Id);
        Assert.NotNull(tokenAfter);
        Assert.NotNull(tokenAfter.RevokedAt);

        var refreshResult = await service.RefreshTokens(new() { UserId = user.Id, RefreshToken = login.Data.RefreshToken });
        Assert.False(refreshResult.IsSuccess);
        Assert.Equal("Invalid or expired Refresh Token", refreshResult.Message);
    }

    [Fact]
    public async Task Logout_WithValidRefreshToken_WhenUserIdNull_RevokesToken()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("09100000006", "Passw0rd!");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var login = await service.Login(new() { PhoneNumber = user.PhoneNumber, Password = "Passw0rd!" });
        Assert.True(login.IsSuccess);
        Assert.NotNull(login.Data?.RefreshToken);

        var logoutResult = await service.Logout(null, login.Data.RefreshToken);
        Assert.True(logoutResult.IsSuccess);

        var tokenAfter = await db.RefreshTokens.FirstOrDefaultAsync(r => r.UserId == user.Id);
        Assert.NotNull(tokenAfter);
        Assert.NotNull(tokenAfter.RevokedAt);

        var refreshResult = await service.RefreshTokens(new() { UserId = user.Id, RefreshToken = login.Data.RefreshToken });
        Assert.False(refreshResult.IsSuccess);
    }

    [Fact]
    public async Task Logout_WithNoUserIdAndNoRefreshToken_ReturnsFailure()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        var logoutResult = await service.Logout(null, null);
        Assert.False(logoutResult.IsSuccess);
        Assert.Contains("required to logout", logoutResult.Message);
    }

    [Fact]
    public async Task Logout_WhenTokenBelongsToDifferentUser_ReturnsFailure()
    {
        await using var db = CreateDbContext();
        var user1 = CreateUser("09100000007", "Passw0rd!");
        var user2 = CreateUser("09100000008", "Passw0rd!");
        user2.Id = 2;
        user2.Email = "user2@hsumchaint.local";
        db.Users.AddRange(user1, user2);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var login1 = await service.Login(new() { PhoneNumber = user1.PhoneNumber, Password = "Passw0rd!" });
        Assert.True(login1.IsSuccess);

        var logoutResult = await service.Logout(user2.Id, login1.Data!.RefreshToken);
        Assert.False(logoutResult.IsSuccess);
        Assert.Contains("Invalid refresh token for current user", logoutResult.Message);
    }

    [Fact]
    public async Task Logout_WhenTokenAlreadyRevoked_ReturnsSuccess_Idempotent()
    {
        await using var db = CreateDbContext();
        var user = CreateUser("09100000009", "Passw0rd!");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var login = await service.Login(new() { PhoneNumber = user.PhoneNumber, Password = "Passw0rd!" });
        Assert.True(login.IsSuccess);

        var firstLogout = await service.Logout(user.Id, login.Data!.RefreshToken);
        Assert.True(firstLogout.IsSuccess);

        var secondLogout = await service.Logout(user.Id, login.Data.RefreshToken);
        Assert.True(secondLogout.IsSuccess);
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new AppDbContext(options);
        RbacTestData.Seed(context);
        context.LoginModes.Add(new LoginMode { Id = 1, Code = LoginModeCodes.PhoneOnly, DisplayName = "Phone only", IsActive = true });
        context.SaveChanges();
        return context;
    }

    private static AuthService CreateService(AppDbContext dbContext)
    {
        var loginModeService = new LoginModeService(dbContext);
        var otpService = new OtpService(
            dbContext,
            loginModeService,
            [new EmailOtpDeliveryStrategy(new NoOpEmailSender())],
            new PasswordHasher<OtpCode>(),
            Options.Create(new HsumChaint.Domain.Configuration.OtpOptions()),
            new NoOpMediator());

        return new AuthService(
            dbContext,
            new PasswordHasher<InfrastructureUser>(),
            Options.Create(new JwtOptions
            {
                Issuer = "https://hsumchaint.local/",
                Audience = "https://hsumchaint.local/",
                Key = "ThisisTheSuperSecureKeyForOPOMProjectCalledHsumChaintAndThisKeyNeedsToBeAtLeast64BytesBecuaseItUsesHmacSha512"
            }),
            new RolePermissionService(dbContext),
            loginModeService,
            otpService,
            new AuthValidationPolicy());
    }

    private sealed class NoOpEmailSender : HsumChaint.Domain.Features.Auth.ServiceInterfaces.IEmailSender
    {
        public Task SendOtpAsync(string email, string otp, DateTime expiresAt, string? purpose = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoOpMediator : MediatR.IMediator
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : MediatR.INotification => Task.CompletedTask;
        public Task<TResponse> Send<TResponse>(MediatR.IRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : MediatR.IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(MediatR.IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static InfrastructureUser CreateUser(string phoneNumber, string password)
    {
        var user = new InfrastructureUser
        {
            Id = 1,
            PhoneNumber = phoneNumber,
            Name = "Test User",
            RoleId = 3,
            Email = "test@hsumchaint.local",
            IsDeleted = false
        };

        user.Password = new PasswordHasher<InfrastructureUser>().HashPassword(user, password);
        return user;
    }
}
