using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;
using HsumChaint.Shared.CommonEnum;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace HsumChaint.Tests;

/// <summary>
/// Isolated per-test WebApplicationFactory host with an InMemory database and seeded RBAC, users, login modes, and monastery space.
/// </summary>
public sealed class FullSystemApiHost : IAsyncDisposable
{
    private readonly string _databaseName = $"FullApi_{Guid.NewGuid()}";

    /// <summary>
    /// Gets the initialized test web application factory.
    /// </summary>
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    /// <summary>
    /// Gets the seeded administrator user ID.
    /// </summary>
    public int AdminUserId => 1001;

    /// <summary>
    /// Gets the seeded primary monk user ID.
    /// </summary>
    public int MonkUserId => 1002;

    /// <summary>
    /// Gets the seeded primary donor user ID.
    /// </summary>
    public int DonorUserId => 1003;

    /// <summary>
    /// Gets the seeded secondary donor user ID.
    /// </summary>
    public int SecondaryDonorUserId => 1004;

    /// <summary>
    /// Gets the seeded primary monastery space ID.
    /// </summary>
    public int PrimaryMonasteryId => 1001;

    /// <summary>
    /// Creates and seeds an isolated <see cref="FullSystemApiHost"/> instance.
    /// </summary>
    public static async Task<FullSystemApiHost> CreateAsync()
    {
        var host = new FullSystemApiHost();
        await host.InitializeAsync();
        return host;
    }

    private async Task InitializeAsync()
    {
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("environment", "Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<AppDbContext>();
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.AddDbContext<AppDbContext>(options => options
                    .UseInMemoryDatabase(_databaseName)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
            });
        });

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        RbacTestData.Seed(db);

        db.LoginModes.AddRange(
            new LoginMode
            {
                Id = 1,
                Code = "PHONE_ONLY",
                DisplayName = "Phone only",
                IsActive = false,
                RequirePhoneVerification = false,
                RequireEmailVerification = false
            },
            new LoginMode
            {
                Id = 2,
                Code = "EMAIL_ONLY",
                DisplayName = "Email only",
                IsActive = false,
                RequirePhoneVerification = false,
                RequireEmailVerification = true
            },
            new LoginMode
            {
                Id = 3,
                Code = "PHONE_OR_EMAIL",
                DisplayName = "Phone or email",
                IsActive = true,
                RequirePhoneVerification = false,
                RequireEmailVerification = false
            });

        var hasher = new PasswordHasher<User>();
        var admin = new User
        {
            Id = AdminUserId,
            Name = "System Admin",
            Email = "admin.fullapi@hsumchaint.local",
            PhoneNumber = "09700000001",
            RoleId = SystemRoles.AdminId,
            IsDeleted = false
        };
        var monk = new User
        {
            Id = MonkUserId,
            Name = "Ashin Fixture",
            Email = "monk.fullapi@hsumchaint.local",
            PhoneNumber = "09700000002",
            RoleId = SystemRoles.MonkId,
            IsDeleted = false
        };
        var donor = new User
        {
            Id = DonorUserId,
            Name = "Donor One",
            Email = "donor1.fullapi@hsumchaint.local",
            PhoneNumber = "09700000003",
            RoleId = SystemRoles.DonorId,
            IsDeleted = false
        };
        var donor2 = new User
        {
            Id = SecondaryDonorUserId,
            Name = "Donor Two",
            Email = "donor2.fullapi@hsumchaint.local",
            PhoneNumber = "09700000004",
            RoleId = SystemRoles.DonorId,
            IsDeleted = false
        };

        foreach (var user in new[] { admin, monk, donor, donor2 })
        {
            user.Password = hasher.HashPassword(user, "Passw0rd!");
        }

        db.Users.AddRange(admin, monk, donor, donor2);
        db.MonkProfiles.Add(new MonkProfile
        {
            Id = 1001,
            UserId = MonkUserId,
            MonasteryName = "Fixture Monastery",
            MonasteryAddress = "Yangon"
        });
        db.MonasterySpaces.Add(new MonasterySpace
        {
            Id = PrimaryMonasteryId,
            MonasteryName = "Fixture Monastery",
            Description = "Seeded monastery space",
            Address = "Yangon",
            CreatedById = MonkUserId,
            IsDeleted = false
        });
        db.MonasteryMembers.AddRange(
            new MonasteryMember
            {
                UserId = MonkUserId,
                MonasterySpaceId = PrimaryMonasteryId,
                SpaceRoleId = SpaceRoles.OwnerId,
                IsOwner = true
            },
            new MonasteryMember
            {
                UserId = DonorUserId,
                MonasterySpaceId = PrimaryMonasteryId,
                SpaceRoleId = SpaceRoles.AdminId,
                IsOwner = false
            });

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Creates an HTTP client bound to the isolated test host.
    /// </summary>
    public HttpClient CreateClient() => Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });

    /// <summary>
    /// Disposes the isolated test host.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Factory != null)
        {
            await Factory.DisposeAsync();
        }
    }

    /// <summary>
    /// Logs in through the HTTP endpoint and returns the login payload.
    /// </summary>
    public static async Task<LoginResponseDto> LoginAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/v1/Auth/login", new { Email = email, Password = "Passw0rd!" });
        var result = await response.Content.ReadFromJsonAsync<Result<LoginResponseDto>>();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(result?.IsSuccess, result?.Message);
        return result!.Data!;
    }

    /// <summary>
    /// Sends an HTTP request and verifies the expected status code, returning the parsed JSON root element when non-empty.
    /// </summary>
    public static async Task<JsonElement?> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        object? payload = null,
        HttpStatusCode expectedStatus = HttpStatusCode.OK,
        string? bearerToken = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        if (payload != null)
        {
            request.Content = JsonContent.Create(payload);
        }

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.StatusCode == expectedStatus,
            $"{method} {path}: expected {(int)expectedStatus} {expectedStatus}, got {(int)response.StatusCode} {response.StatusCode}: {body}");

        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }
}

/// <summary>
/// Full HTTP integration test suite covering all non-OTP API endpoints and audit regression fixes.
/// </summary>
public class FullSystemApiEndpointTests
{
    /// <summary>
    /// Verifies non-OTP Auth endpoints (login-mode, login, refresh-token, logout) and unauthenticated rejection on protected routes.
    /// </summary>
    [Fact]
    public async Task AuthNonOtpEndpoints_SupportLoginRefreshLogout_AndRejectUnauthenticated()
    {
        // Arrange
        await using var host = await FullSystemApiHost.CreateAsync();
        using var client = host.CreateClient();

        // Act & Assert
        var loginMode = await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/Auth/login-mode");
        Assert.True(loginMode!.Value.GetProperty("isSuccess").GetBoolean());

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/admin/summary", expectedStatus: HttpStatusCode.Unauthorized);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/User", expectedStatus: HttpStatusCode.Unauthorized);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/roles", expectedStatus: HttpStatusCode.Unauthorized);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/space-roles", expectedStatus: HttpStatusCode.Unauthorized);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/Auth/login",
            new { Email = "admin.fullapi@hsumchaint.local", Password = "WrongPassword!" },
            HttpStatusCode.BadRequest);

        var login = await FullSystemApiHost.LoginAsync(client, "donor2.fullapi@hsumchaint.local");
        var refreshed = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/Auth/refresh-token",
            new RefreshTokenRequestDto { UserId = login.ID, RefreshToken = login.RefreshToken });
        var rotatedRefresh = refreshed!.Value.GetProperty("data").GetProperty("refreshToken").GetString()!;

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/Auth/logout",
            new LogoutRequestDto { RefreshToken = rotatedRefresh },
            bearerToken: login.AccessToken);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/Auth/refresh-token",
            new RefreshTokenRequestDto { UserId = login.ID, RefreshToken = rotatedRefresh },
            HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies System Role and Space Role endpoints, soft-deleted role reactivation on POST, and duplicate rejection on PUT.
    /// </summary>
    [Fact]
    public async Task RoleAndSpaceRoleEndpoints_SupportCrudReactivationAndSafeDuplicateHandling()
    {
        // Arrange
        await using var host = await FullSystemApiHost.CreateAsync();
        using var client = host.CreateClient();
        var admin = await FullSystemApiHost.LoginAsync(client, "admin.fullapi@hsumchaint.local");
        var donor = await FullSystemApiHost.LoginAsync(client, "donor1.fullapi@hsumchaint.local");
        var suffix = Guid.NewGuid().ToString("N")[..6];

        // Act & Assert - System Roles & Permissions
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/permissions?PageNumber=1&PageSize=50", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/roles?PageNumber=1&PageSize=20", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/roles/1", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles",
            new { Name = $"Denied_{suffix}", PermissionIds = new[] { 1 } },
            HttpStatusCode.Forbidden,
            donor.AccessToken);

        var roleCreated = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles",
            new { Name = $"SysRole_{suffix}", PermissionIds = new[] { 1, 4 } },
            bearerToken: admin.AccessToken);
        var roleId = roleCreated!.Value.GetProperty("data").GetProperty("id").GetInt32();

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/roles/{roleId}",
            new { Name = $"SysRoleUpd_{suffix}", PermissionIds = new[] { 1, 4, 7 } },
            bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/assign-permissions",
            new { RoleId = roleId, PermissionIds = new[] { 1, 7 } },
            bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/roles/{roleId}", bearerToken: admin.AccessToken);

        // Recreating a soft-deleted system role with different casing reactivates it cleanly.
        var roleReactivated = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles",
            new { Name = $"SYSROLEUPD_{suffix.ToUpperInvariant()}", PermissionIds = new[] { 1 } },
            bearerToken: admin.AccessToken);
        Assert.Equal(roleId, roleReactivated!.Value.GetProperty("data").GetProperty("id").GetInt32());
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/roles/{roleId}", bearerToken: admin.AccessToken);

        // Renaming another system role to a soft-deleted role name returns 400 BadRequest.
        var secondSysRole = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles",
            new { Name = $"SysRoleSecond_{suffix}", PermissionIds = new[] { 1 } },
            bearerToken: admin.AccessToken);
        var secondSysRoleId = secondSysRole!.Value.GetProperty("data").GetProperty("id").GetInt32();

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/roles/{secondSysRoleId}",
            new { Name = $"sysroleupd_{suffix.ToLowerInvariant()}", PermissionIds = new[] { 1 } },
            HttpStatusCode.BadRequest,
            admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/roles/{secondSysRoleId}", bearerToken: admin.AccessToken);

        // Act & Assert - Space Roles & Space Permissions
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/space-permissions?PageNumber=1&PageSize=50", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/space-roles?PageNumber=1&PageSize=20", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/space-roles/1", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/space-roles",
            new { Name = $"DeniedSpace_{suffix}", Description = "Denied", PermissionIds = new[] { 1 } },
            HttpStatusCode.Forbidden,
            donor.AccessToken);

        var spaceRoleCreated = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/space-roles",
            new { Name = $"SpaceRole_{suffix}", Description = "Temp", PermissionIds = new[] { 1, 6 } },
            bearerToken: admin.AccessToken);
        var spaceRoleId = spaceRoleCreated!.Value.GetProperty("data").GetProperty("id").GetInt32();

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/space-roles/{spaceRoleId}",
            new { Name = $"SpaceRoleUpd_{suffix}", Description = "Updated", PermissionIds = new[] { 1, 6, 14 } },
            bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/space-roles/assign-permissions",
            new { SpaceRoleId = spaceRoleId, PermissionIds = new[] { 1, 14 } },
            bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/space-roles/{spaceRoleId}", bearerToken: admin.AccessToken);

        // Renaming another space role to a soft-deleted name returns 400 BadRequest instead of crashing with 500.
        var secondSpaceRole = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/space-roles",
            new { Name = $"SpaceRoleSecond_{suffix}", Description = "Second", PermissionIds = new[] { 1 } },
            bearerToken: admin.AccessToken);
        var secondSpaceRoleId = secondSpaceRole!.Value.GetProperty("data").GetProperty("id").GetInt32();

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/space-roles/{secondSpaceRoleId}",
            new { Name = $"SpaceRoleUpd_{suffix}", Description = "Collide", PermissionIds = new[] { 1 } },
            HttpStatusCode.BadRequest,
            admin.AccessToken);

        // Recreating a soft-deleted space role with different casing via POST reactivates it cleanly.
        var spaceReactivated = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/space-roles",
            new { Name = $"spaceroleupd_{suffix.ToLowerInvariant()}", Description = "Reactivated", PermissionIds = new[] { 1, 6 } },
            bearerToken: admin.AccessToken);
        Assert.Equal(spaceRoleId, spaceReactivated!.Value.GetProperty("data").GetProperty("id").GetInt32());
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/space-roles/{spaceRoleId}", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/space-roles/{secondSpaceRoleId}", bearerToken: admin.AccessToken);
    }

    /// <summary>
    /// Verifies all User endpoints, IDOR restrictions, and self-deletion / last-admin / active-owner deletion guards.
    /// </summary>
    [Fact]
    public async Task UserEndpoints_SupportCrudProfileSettingsFeeds_AndEnforceDeletionSafeguards()
    {
        // Arrange
        await using var host = await FullSystemApiHost.CreateAsync();
        using var client = host.CreateClient();
        var admin = await FullSystemApiHost.LoginAsync(client, "admin.fullapi@hsumchaint.local");
        var donor = await FullSystemApiHost.LoginAsync(client, "donor1.fullapi@hsumchaint.local");
        var suffix = Guid.NewGuid().ToString("N")[..6];

        var tempMonk = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/admin/users",
            new
            {
                Name = $"Temp Monk {suffix}",
                PhoneNumber = $"09711{Random.Shared.Next(10000, 99999)}",
                Password = "Passw0rd!",
                RoleId = SystemRoles.MonkId,
                Email = $"tempmonk.{suffix}@hsumchaint.local",
                MonasteryName = $"Temp Mon {suffix}",
                MonasteryAddress = "Yangon"
            },
            bearerToken: admin.AccessToken);
        var tempMonkId = tempMonk!.Value.GetProperty("data").GetProperty("id").GetInt32();

        var tempDonor = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/admin/users",
            new
            {
                Name = $"Temp Donor {suffix}",
                PhoneNumber = $"09722{Random.Shared.Next(10000, 99999)}",
                Password = "Passw0rd!",
                RoleId = SystemRoles.DonorId,
                Email = $"tempdonor.{suffix}@hsumchaint.local"
            },
            bearerToken: admin.AccessToken);
        var tempDonorId = tempDonor!.Value.GetProperty("data").GetProperty("id").GetInt32();

        // Act & Assert - Self-deletion & active monastery owner deletion guards on DELETE /api/v1/User/{id}
        var selfDelete = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/User/{host.AdminUserId}",
            expectedStatus: HttpStatusCode.BadRequest,
            bearerToken: admin.AccessToken);
        Assert.Contains("own account", selfDelete!.Value.GetProperty("message").GetString(), StringComparison.OrdinalIgnoreCase);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/User/{host.MonkUserId}",
            expectedStatus: HttpStatusCode.BadRequest,
            bearerToken: admin.AccessToken);

        // Act & Assert - Standard User endpoints & ownership checks
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/User", expectedStatus: HttpStatusCode.Forbidden, bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/User?PageNumber=1&PageSize=10", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.DonorUserId}", bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.MonkUserId}", expectedStatus: HttpStatusCode.Forbidden, bearerToken: donor.AccessToken);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            "/api/v1/User",
            new
            {
                Id = tempDonorId,
                Name = $"Temp Donor Edited {suffix}",
                PhoneNumber = $"09723{Random.Shared.Next(10000, 99999)}",
                RoleId = SystemRoles.DonorId,
                Email = $"tempdonor.{suffix}@hsumchaint.local"
            },
            bearerToken: admin.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.DonorUserId}/invitations?PageNumber=1&PageSize=10", bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.DonorUserId}/invitations/feed?PageSize=10", bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.DonorUserId}/invited-by-list?PageNumber=1&PageSize=10", bearerToken: donor.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.DonorUserId}/notification?PageNumber=1&PageSize=10", bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.DonorUserId}/notification/feed?PageSize=10", bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/User/{tempDonorId}/notification", bearerToken: admin.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{tempMonkId}/monk-profile", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/v1/User/{tempMonkId}/monk-profile",
            new { MonasteryName = $"Patched {suffix}", MonasteryAddress = "Mandalay" },
            bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/User/{tempMonkId}/monk-profile", bearerToken: admin.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/User/{host.DonorUserId}/settings", bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/User/{host.DonorUserId}/settings",
            new
            {
                PickupNotificationTime = "2026-12-13T07:00:00Z",
                DropoffNotificationTime = "2026-12-13T11:00:00Z",
                PickupTime = "2026-12-13T07:30:00Z",
                DropoffTime = "2026-12-13T11:30:00Z"
            },
            bearerToken: donor.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Put, $"/api/v1/User/{host.DonorUserId}/push-token", new { Token = "test-phone-token" }, bearerToken: donor.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/User/{tempDonorId}", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/admin/users/{tempMonkId}", bearerToken: admin.AccessToken);
    }

    /// <summary>
    /// Verifies that deleting the last active Admin by a non-self caller is rejected while deleting an Admin succeeds when another active Admin exists.
    /// </summary>
    [Fact]
    public async Task DeleteUser_EnforcesLastActiveAdminGuard_AndAllowsDeletingSecondAdmin()
    {
        // Arrange
        await using var host = await FullSystemApiHost.CreateAsync();
        using var client = host.CreateClient();
        var admin = await FullSystemApiHost.LoginAsync(client, "admin.fullapi@hsumchaint.local");
        var suffix = Guid.NewGuid().ToString("N")[..6];

        var permsDoc = await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/permissions?PageNumber=1&PageSize=50", bearerToken: admin.AccessToken);
        var usersManagePermId = permsDoc!.Value.GetProperty("data").EnumerateArray()
            .First(p => p.GetProperty("name").GetString() == Permissions.Users.Manage)
            .GetProperty("id").GetInt32();

        var managerRole = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles",
            new { Name = $"UserManager_{suffix}", PermissionIds = new[] { usersManagePermId } },
            bearerToken: admin.AccessToken);
        var managerRoleId = managerRole!.Value.GetProperty("data").GetProperty("id").GetInt32();

        var managerEmail = $"manager.{suffix}@hsumchaint.local";
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/admin/users",
            new
            {
                Name = $"User Manager {suffix}",
                PhoneNumber = $"09755{Random.Shared.Next(10000, 99999)}",
                Password = "Passw0rd!",
                RoleId = managerRoleId,
                Email = managerEmail
            },
            bearerToken: admin.AccessToken);
        var manager = await FullSystemApiHost.LoginAsync(client, managerEmail);

        // Act & Assert - Non-self caller cannot delete the sole active Admin
        var lastAdminAttempt = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/User/{host.AdminUserId}",
            expectedStatus: HttpStatusCode.BadRequest,
            bearerToken: manager.AccessToken);
        Assert.Contains("last active Admin", lastAdminAttempt!.Value.GetProperty("message").GetString(), StringComparison.OrdinalIgnoreCase);

        // Act & Assert - When a second active Admin exists, deleting one Admin succeeds
        var secondAdmin = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/admin/users",
            new
            {
                Name = $"Second Admin {suffix}",
                PhoneNumber = $"09766{Random.Shared.Next(10000, 99999)}",
                Password = "Passw0rd!",
                RoleId = SystemRoles.AdminId,
                Email = $"admin2.{suffix}@hsumchaint.local"
            },
            bearerToken: admin.AccessToken);
        var secondAdminId = secondAdmin!.Value.GetProperty("data").GetProperty("id").GetInt32();

        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/User/{secondAdminId}", bearerToken: admin.AccessToken);
    }

    /// <summary>
    /// Verifies all 18 Monastery endpoints including anonymous public reads, creation, invitations, members, roles, and deletion.
    /// </summary>
    [Fact]
    public async Task MonasteryEndpoints_SupportPublicReadsCrudInvitationsMembersAndPermissions()
    {
        // Arrange
        await using var host = await FullSystemApiHost.CreateAsync();
        using var client = host.CreateClient();
        var monk = await FullSystemApiHost.LoginAsync(client, "monk.fullapi@hsumchaint.local");
        var donor2 = await FullSystemApiHost.LoginAsync(client, "donor2.fullapi@hsumchaint.local");
        var suffix = Guid.NewGuid().ToString("N")[..6];

        // Act & Assert - Public reads
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/monasteries?PageNumber=1&PageSize=10");
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/monasteries/feed?PageSize=10");
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/monasteries/search?Keyword=Fixture&PageNumber=1&PageSize=10");
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/monasteries/search/feed?Keyword=Fixture&PageSize=10");

        // Act & Assert - Space CRUD & mine
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/monasteries/mine?PageNumber=1&PageSize=10", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/monasteries/mine/feed?PageSize=10", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/monasteries",
            new { MonasteryName = $"Denied {suffix}", Description = "d", Address = "a" },
            HttpStatusCode.Forbidden,
            donor2.AccessToken);

        var created = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/monasteries",
            new { MonasteryName = $"Space_{suffix}", Description = "Test space", Address = "Yangon" },
            bearerToken: monk.AccessToken);
        var spaceId = created!.Value.GetProperty("data").GetProperty("id").GetInt32();

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/monasteries/{spaceId}", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/monasteries/{spaceId}", expectedStatus: HttpStatusCode.Forbidden, bearerToken: donor2.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Patch,
            $"/api/v1/monasteries/{spaceId}",
            new { MonasteryName = $"SpaceUpd_{suffix}", Description = "Updated", Address = "Bago" },
            bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/monasteries/{spaceId}/permissions", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/monasteries/{spaceId}/roles", bearerToken: monk.AccessToken);

        // Act & Assert - Invitations & Members
        var invite = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/monasteries/{spaceId}/invitations",
            new { UserId = host.SecondaryDonorUserId, SpaceRoleId = SpaceRoles.EditorId },
            bearerToken: monk.AccessToken);
        var inviteId = invite!.Value.GetProperty("data").GetProperty("invitationId").GetInt32();

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/monasteries/invitations/{inviteId}/respond",
            new { Status = (int)InvitationStatus.Accept },
            bearerToken: donor2.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/monasteries/{spaceId}/members?PageNumber=1&PageSize=10", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/monasteries/{spaceId}/members/feed?PageSize=10", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/monasteries/{spaceId}/members/{host.SecondaryDonorUserId}/role",
            new { SpaceRoleId = SpaceRoles.ViewerId },
            bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Delete,
            $"/api/v1/monasteries/{spaceId}/members/{host.SecondaryDonorUserId}",
            bearerToken: monk.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/monasteries/{spaceId}", bearerToken: monk.AccessToken);
    }

    /// <summary>
    /// Verifies all 16 Donation endpoints across single, batch, and recurring lifecycles.
    /// </summary>
    [Fact]
    public async Task DonationEndpoints_SupportFullLifecycleAcrossSingleBatchAndRecurring()
    {
        // Arrange
        await using var host = await FullSystemApiHost.CreateAsync();
        using var client = host.CreateClient();
        var admin = await FullSystemApiHost.LoginAsync(client, "admin.fullapi@hsumchaint.local");
        var monk = await FullSystemApiHost.LoginAsync(client, "monk.fullapi@hsumchaint.local");
        var donor = await FullSystemApiHost.LoginAsync(client, "donor1.fullapi@hsumchaint.local");

        // Act & Assert
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/donations/statuses");

        var reqCreated = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/donations/request",
            new
            {
                MonasterySpaceId = host.PrimaryMonasteryId,
                DonationType = (int)DonationType.Food,
                Note = "Morning meal",
                Amount = 50000,
                Quantity = 5,
                PickupTime = "2026-12-20T06:00:00Z",
                DropoffTime = "2026-12-20T09:00:00Z"
            },
            bearerToken: donor.AccessToken);
        var reqData = reqCreated!.Value.GetProperty("data");
        var reqId = reqData.GetProperty("id").GetInt32();
        Assert.Equal(JsonValueKind.Number, reqData.GetProperty("donationType").ValueKind);
        Assert.Equal((int)DonationType.Food, reqData.GetProperty("donationType").GetInt32());

        var manualCreated = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/donations/manual",
            new
            {
                MonasterySpaceId = host.PrimaryMonasteryId,
                DonationType = (int)DonationType.Money,
                Note = "Manual gift",
                Amount = 100000,
                Quantity = 1,
                DonorId = host.DonorUserId,
                DonorName = "Donor One"
            },
            bearerToken: monk.AccessToken);
        var manualId = manualCreated!.Value.GetProperty("data").GetProperty("id").GetInt32();

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/donations/batch",
            new
            {
                MonasterySpaceId = host.PrimaryMonasteryId,
                Donations = new[]
                {
                    new { MonasterySpaceId = host.PrimaryMonasteryId, DonationType = (int)DonationType.Supplies, Note = "Batch 1", Amount = 10000, Quantity = 2, DonorName = "Walk-in" }
                }
            },
            bearerToken: monk.AccessToken);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/donations/recurring/request",
            new
            {
                TimeZoneOffsetMinutes = 390,
                MonasterySpaceId = host.PrimaryMonasteryId,
                DonationType = (int)DonationType.Food,
                Note = "Recurring req",
                Amount = 20000,
                Quantity = 1,
                StartDate = "2026-12-15T00:00:00Z",
                DayOfMonth = 15,
                MonthsCount = 2,
                PickupTimeOfDay = "06:30:00",
                DropoffTimeOfDay = "09:30:00"
            },
            bearerToken: donor.AccessToken);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/donations/recurring/manual",
            new
            {
                TimeZoneOffsetMinutes = 390,
                MonasterySpaceId = host.PrimaryMonasteryId,
                DonationType = (int)DonationType.Money,
                Note = "Recurring manual",
                Amount = 30000,
                Quantity = 1,
                StartDate = "2026-12-15T00:00:00Z",
                DayOfMonth = 15,
                MonthsCount = 2,
                DonorName = "Monthly Donor"
            },
            bearerToken: monk.AccessToken);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/donations?MonasterySpaceId={host.PrimaryMonasteryId}&PageNumber=1&PageSize=10", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/donations/feed?MonasterySpaceId={host.PrimaryMonasteryId}&PageSize=10", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/donations/calendar?MonasterySpaceId={host.PrimaryMonasteryId}&Year=2026&Month=12", bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/donations/{reqId}", bearerToken: donor.AccessToken);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/donations/{reqId}/review",
            new { Status = (int)DonationStatus.Accepted, Note = "Approved" },
            bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/donations/{reqId}/schedule",
            new { PickupTime = "2026-12-21T06:00:00Z", DropoffTime = "2026-12-21T09:00:00Z" },
            bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Post, $"/api/v1/donations/{reqId}/complete", bearerToken: monk.AccessToken);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/donations/{manualId}/status",
            new { Status = (int)DonationStatus.Scheduled, Note = "Updated status" },
            bearerToken: monk.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Post, $"/api/v1/donations/{manualId}/cancel", bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/donations/{manualId}", bearerToken: admin.AccessToken);
    }

    /// <summary>
    /// Verifies NotificationsController authorization and ownership rules plus all Admin workflow endpoints including created notification ID.
    /// </summary>
    [Fact]
    public async Task NotificationsAuthAndAdminWorkflowEndpoints_EnforceSecurityAndReturnCreatedIds()
    {
        // Arrange
        await using var host = await FullSystemApiHost.CreateAsync();
        using var client = host.CreateClient();
        var admin = await FullSystemApiHost.LoginAsync(client, "admin.fullapi@hsumchaint.local");
        var monk = await FullSystemApiHost.LoginAsync(client, "monk.fullapi@hsumchaint.local");
        var donor = await FullSystemApiHost.LoginAsync(client, "donor1.fullapi@hsumchaint.local");

        // Act & Assert - NotificationsController rejects unauthenticated callers (401)
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/Notifications/create",
            new { UserId = host.DonorUserId, NotificationType = "System", Message = "Unauth" },
            HttpStatusCode.Unauthorized);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Patch,
            "/api/v1/Notifications/read-noti",
            new { NotificationId = 1, UserId = host.DonorUserId },
            HttpStatusCode.Unauthorized);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Delete,
            "/api/v1/Notifications/delete",
            new { NotificationId = 1, UserId = host.DonorUserId },
            HttpStatusCode.Unauthorized);

        // Act & Assert - Authenticated owner/admin succeeds; cross-user read/delete is forbidden (403)
        var legacyCreated = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/Notifications/create",
            new { UserId = host.DonorUserId, NotificationType = "System", Message = "Auth test" },
            bearerToken: admin.AccessToken);
        var legacyNotiId = legacyCreated!.Value.GetProperty("data").GetProperty("notificationId").GetInt32();

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Patch,
            "/api/v1/Notifications/read-noti",
            new { NotificationId = legacyNotiId, UserId = host.DonorUserId },
            HttpStatusCode.Forbidden,
            monk.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Delete,
            "/api/v1/Notifications/delete",
            new { NotificationId = legacyNotiId, UserId = host.DonorUserId },
            HttpStatusCode.Forbidden,
            monk.AccessToken);

        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Patch,
            "/api/v1/Notifications/read-noti",
            new { NotificationId = legacyNotiId, UserId = host.DonorUserId },
            bearerToken: donor.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Delete,
            "/api/v1/Notifications/delete",
            new { NotificationId = legacyNotiId, UserId = host.DonorUserId },
            bearerToken: donor.AccessToken);

        // Act & Assert - Admin endpoints (including returned notification ID)
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/admin/summary", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/admin/donations?PageNumber=1&PageSize=5", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, $"/api/v1/admin/monasteries/{host.PrimaryMonasteryId}", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/admin/login-modes", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Put,
            "/api/v1/admin/login-mode",
            new { Code = "PHONE_OR_EMAIL", RequirePhoneVerification = false, RequireEmailVerification = false },
            bearerToken: admin.AccessToken);

        var tempInv = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/monasteries/{host.PrimaryMonasteryId}/invitations",
            new { UserId = host.SecondaryDonorUserId, SpaceRoleId = SpaceRoles.ViewerId },
            bearerToken: monk.AccessToken);
        var tempInvId = tempInv!.Value.GetProperty("data").GetProperty("invitationId").GetInt32();

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/admin/invitations?PageNumber=1&PageSize=10", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/admin/invitations/{tempInvId}", bearerToken: admin.AccessToken);

        var createdAdminNoti = await FullSystemApiHost.SendAsync(
            client,
            HttpMethod.Post,
            "/api/v1/admin/notifications",
            new { UserId = host.AdminUserId, Message = "Admin workflow noti", Type = (int)NotificationType.System },
            bearerToken: admin.AccessToken);
        var adminNotiId = createdAdminNoti!.Value.GetProperty("data").GetProperty("id").GetInt32();
        Assert.True(adminNotiId > 0);

        await FullSystemApiHost.SendAsync(client, HttpMethod.Get, "/api/v1/admin/notifications?PageNumber=1&PageSize=10", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Patch, $"/api/v1/admin/notifications/{adminNotiId}/read", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Post, "/api/v1/admin/notifications/read-all", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/admin/notifications/{adminNotiId}", bearerToken: admin.AccessToken);
        await FullSystemApiHost.SendAsync(client, HttpMethod.Delete, "/api/v1/admin/notifications", bearerToken: admin.AccessToken);
    }
}
