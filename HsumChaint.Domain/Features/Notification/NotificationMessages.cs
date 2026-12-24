using HsumChaint.Shared.Authorization;
using HsumChaint.Shared.CommonEnum;

namespace HsumChaint.Domain.Features.Notification;

/// <summary>Builds Burmese titles and messages for push and in-app notifications.</summary>
public static class NotificationMessages
{
    /// <summary>Title used for incoming donation requests.</summary>
    public const string DonationRequestTitle = "အလှူ တောင်းခံချက်";

    /// <summary>Returns the default Burmese title for a notification type.</summary>
    public static string GetTitleForType(NotificationType type)
    {
        return type switch
        {
            NotificationType.Invitation => "ကျောင်း ဖိတ်ကြားချက်",
            NotificationType.Donation => "အလှူ အခြေအနေ",
            NotificationType.System => "အသိပေးချက်",
            NotificationType.Hsum_Chaint => "ဆွမ်းချိုင့် သတိပေးချက်",
            _ => "အသိပေးချက်"
        };
    }

    /// <summary>Message for a new donation request sent to space managers.</summary>
    public static string DonationRequested(string spaceName, int monthsCount)
    {
        return monthsCount > 1
            ? $"{spaceName} သို့ {monthsCount} လစာ လစဉ်ဆွမ်းလှူဒါန်းမှု တောင်းခံချက်အသစ် ရောက်ရှိနေပါသည်။"
            : $"{spaceName} သို့ အလှူရှင်တစ်ဦးထံမှ ဆွမ်းလှူဒါန်းမှု တောင်းခံချက်အသစ် ရောက်ရှိနေပါသည်။";
    }

    /// <summary>Message for a manually recorded donation sent to the donor.</summary>
    public static string DonationRecorded(string spaceName, int monthsCount)
    {
        return monthsCount > 1
            ? $"{spaceName} မှ သင့် {monthsCount} လစာ လစဉ်ဆွမ်းလှူဒါန်းမှုကို မှတ်တမ်းတင်ပြီးပါပြီ။"
            : $"{spaceName} မှ သင့်ဆွမ်းလှူဒါန်းမှုကို မှတ်တမ်းတင်ပြီးပါပြီ။";
    }

    /// <summary>Message for a donation status update sent to the donor.</summary>
    public static string? DonationStatusForDonor(string spaceName, DonationStatus status)
    {
        return status switch
        {
            DonationStatus.Accepted => $"{spaceName} မှ သင့်ဆွမ်းလှူဒါန်းမှုကို လက်ခံပြီးပါပြီ။",
            DonationStatus.Rejected => $"{spaceName} မှ သင့်ဆွမ်းလှူဒါန်းမှုကို လက်မခံနိုင်ပါ။",
            DonationStatus.Scheduled => $"{spaceName} မှ ဆွမ်းချိုင့် ပို့/ယူမည့်အချိန်ကို သတ်မှတ်ပြီးပါပြီ။",
            DonationStatus.Completed => $"{spaceName} သို့ ဆွမ်းကပ်လှူမှု ပြီးစီးပါပြီ။ သာဓု သာဓု သာဓု။",
            DonationStatus.Cancelled => $"{spaceName} မှ သင့်ဆွမ်းလှူဒါန်းမှုကို ပယ်ဖျက်လိုက်ပါသည်။",
            _ => null
        };
    }

    /// <summary>Message for a donor-initiated cancellation sent to space managers.</summary>
    public static string DonationCancelledByDonor(string donorName, string spaceName)
    {
        return $"အလှူရှင် {donorName} က {spaceName} သို့ ဆွမ်းလှူဒါန်းမှုကို ပယ်ဖျက်လိုက်ပါသည်။";
    }

    /// <summary>Returns the Burmese display name for a built-in space role, or the original name for custom roles.</summary>
    public static string FormatSpaceRoleName(string? roleName)
    {
        return roleName switch
        {
            SpaceRoles.Owner => "ကျောင်းထိုင်",
            SpaceRoles.Admin => "စီမံခန့်ခွဲသူ",
            SpaceRoles.Editor => "အယ်ဒီတာ",
            SpaceRoles.Viewer => "ကြည့်ရှုသူ",
            _ => roleName ?? string.Empty
        };
    }

    /// <summary>Message for a new monastery space invitation.</summary>
    public static string InvitationSent(string spaceName, string roleName)
    {
        return $"{spaceName} မှ {FormatSpaceRoleName(roleName)} အဖြစ် ပါဝင်ရန် ဖိတ်ကြားထားပါသည်။";
    }

    /// <summary>Message for an accepted or declined invitation sent to the inviter.</summary>
    public static string InvitationResponded(string userName, string spaceName, bool accepted)
    {
        return accepted
            ? $"{userName} က {spaceName} ဖိတ်ကြားချက်ကို လက်ခံလိုက်ပါပြီ။"
            : $"{userName} က {spaceName} ဖိတ်ကြားချက်ကို ငြင်းပယ်လိုက်ပါသည်။";
    }

    /// <summary>Message when a member's space role changes.</summary>
    public static string MemberRoleChanged(string spaceName, string roleName)
    {
        return $"{spaceName} တွင် သင့်ရာထူးကို {FormatSpaceRoleName(roleName)} အဖြစ် ပြောင်းလဲလိုက်ပါသည်။";
    }

    /// <summary>Message when a member is removed from a space.</summary>
    public static string MemberRemoved(string spaceName)
    {
        return $"သင့်ကို {spaceName} မှ ဖယ်ရှားလိုက်ပါသည်။";
    }

    /// <summary>Message when a monastery space is deleted.</summary>
    public static string MonasteryDeleted(string spaceName)
    {
        return $"{spaceName} ကို ပိတ်သိမ်းလိုက်ပါသည်။";
    }

    /// <summary>Pickup reminder message sent to space managers for tomorrow's donors.</summary>
    public static string PickupReminderForManagers(string spaceName, int donorCount)
    {
        return $"မနက်ဖြန် {spaceName} တွင် အလှူရှင် {donorCount} ဦး ရှိပါသည်။ ဆွမ်းချိုင့် ပို့ရန် မမေ့ပါနှင့်။";
    }

    /// <summary>Pickup reminder message sent to a donor for tomorrow's donation.</summary>
    public static string PickupReminderForDonor(string spaceName)
    {
        return $"မနက်ဖြန် {spaceName} သို့ ဆွမ်းလှူဒါန်းရန် ရှိပါသည်။";
    }

    /// <summary>Dropoff reminder message sent to space managers for today's donors.</summary>
    public static string DropoffReminderForManagers(string spaceName, int donorCount)
    {
        return $"ယနေ့ {spaceName} တွင် အလှူရှင် {donorCount} ဦးထံမှ ဆွမ်းချိုင့် ပြန်ယူရန် ရှိပါသည်။";
    }

    /// <summary>Dropoff reminder message sent to a donor for today's container return.</summary>
    public static string DropoffReminderForDonor(string spaceName)
    {
        return $"ယနေ့ {spaceName} ၏ ဆွမ်းချိုင့်ကို ပြန်လည်ပေးအပ်ရန် ရှိပါသည်။";
    }
}
