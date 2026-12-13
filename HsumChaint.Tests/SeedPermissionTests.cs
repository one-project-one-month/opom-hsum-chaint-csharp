using HsumChaint.Shared.Authorization;
using Xunit;

namespace HsumChaint.Tests;

/// <summary>
/// Verifies fresh database seed scripts include all required system and space RBAC permissions.
/// </summary>
public class SeedPermissionTests
{
    /// <summary>
    /// Verifies that the fresh seed script includes every system permission, Monk donation permissions, and every space permission.
    /// </summary>
    [Fact]
    public void FreshDatabaseSeed_ContainsEverySystemPermissionRequiredByApi()
    {
        // Arrange
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "HsumChaint.Database", "Scripts")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var seed = File.ReadAllText(Path.Combine(directory!.FullName, "HsumChaint.Database", "Scripts", "001_seed_test_data.sql"));

        // Act
        var permissions = seed.Split("-- 2. System Permissions")[1].Split("-- Admin access")[0];
        var monkPermissions = seed.Split("SELECT 2, id, 0 FROM `Permission`")[1].Split("SELECT 3, id, 0 FROM `Permission`")[0];
        var spacePermissions = seed.Split("-- 4. Space Permissions")[1].Split("-- 5. Space Role Permissions")[0];

        // Assert
        foreach (var permission in Permissions.All)
        {
            Assert.Contains($"('{permission}', 0)", permissions);
        }

        Assert.Contains($"'{Permissions.Donation.Create}'", monkPermissions);
        Assert.Contains($"'{Permissions.Donation.Delete}'", monkPermissions);

        foreach (var spacePermission in SpacePermissions.All)
        {
            Assert.Contains($"('{spacePermission}',", spacePermissions);
        }
    }
}
