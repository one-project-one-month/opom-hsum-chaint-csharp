using System;
using System.Threading;
using System.Threading.Tasks;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces;

/// <summary>
/// Strategy contract for validating destinations and dispatching one-time passwords (OTPs) over a specific channel.
/// </summary>
public interface IOtpDeliveryStrategy
{
    /// <summary>
    /// Gets the normalized channel identifier supported by this strategy (for example, <see cref="OtpChannels.Email"/>).
    /// </summary>
    string Channel { get; }

    /// <summary>
    /// Validates whether the provided normalized destination is valid for this delivery channel.
    /// </summary>
    /// <param name="destination">The normalized destination value to validate.</param>
    /// <returns><see langword="true"/> if the destination is valid for this channel; otherwise, <see langword="false"/>.</returns>
    bool IsDestinationValid(string destination);

    /// <summary>
    /// Dispatches the generated OTP code to the specified destination.
    /// </summary>
    /// <param name="destination">The validated recipient destination.</param>
    /// <param name="otp">The plaintext one-time password code.</param>
    /// <param name="expiresAt">The UTC timestamp when the code expires.</param>
    /// <param name="purpose">The normalized OTP purpose.</param>
    Task SendOtpAsync(string destination, string otp, DateTime expiresAt, string purpose, CancellationToken cancellationToken = default);
}
