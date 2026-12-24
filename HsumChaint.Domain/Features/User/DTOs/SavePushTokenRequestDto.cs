namespace HsumChaint.Domain.Features.User.DTOs;

/// <summary>Request to save the push token of the signed-in user's phone.</summary>
public class SavePushTokenRequestDto
{
    /// <summary>Longest token the <c>User.fcm_token</c> column can hold.</summary>
    public const int MaxTokenLength = 255;

    /// <summary>Firebase Cloud Messaging registration token. Never log it or return it in a response.</summary>
    public string? Token { get; set; }
}
