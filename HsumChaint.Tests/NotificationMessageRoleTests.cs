using HsumChaint.Domain.Features.Notification;
using HsumChaint.Shared.Authorization;
using Xunit;

namespace HsumChaint.Tests;

public class NotificationMessageRoleTests
{
    [Theory]
    [InlineData(SpaceRoles.Owner, "ကျောင်းထိုင်")]
    [InlineData(SpaceRoles.Admin, "စီမံခန့်ခွဲသူ")]
    [InlineData(SpaceRoles.Editor, "အယ်ဒီတာ")]
    [InlineData(SpaceRoles.Viewer, "ကြည့်ရှုသူ")]
    [InlineData("Custom Role", "Custom Role")]
    public void FormatSpaceRoleName_UsesBurmeseForBuiltInsAndKeepsCustomName(string roleName, string expected)
    {
        // Arrange
        var input = roleName;

        // Act
        var displayName = NotificationMessages.FormatSpaceRoleName(input);

        // Assert
        Assert.Equal(expected, displayName);
    }

    [Fact]
    public void InvitationAndRoleChangeMessages_UseBurmeseRoleName()
    {
        // Arrange
        var spaceName = "ဆွမ်းကျောင်း";

        // Act
        var invitationMessage = NotificationMessages.InvitationSent(spaceName, SpaceRoles.Editor);
        var roleChangeMessage = NotificationMessages.MemberRoleChanged(spaceName, SpaceRoles.Admin);
        var customMessage = NotificationMessages.InvitationSent(spaceName, "Custom Reviewer");

        // Assert
        Assert.Contains("အယ်ဒီတာ", invitationMessage);
        Assert.DoesNotContain(SpaceRoles.Editor, invitationMessage);
        Assert.Contains("စီမံခန့်ခွဲသူ", roleChangeMessage);
        Assert.DoesNotContain(SpaceRoles.Admin, roleChangeMessage);
        Assert.Contains("Custom Reviewer", customMessage);
    }
}
