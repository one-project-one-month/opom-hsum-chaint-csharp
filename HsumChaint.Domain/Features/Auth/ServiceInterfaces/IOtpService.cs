using System.Threading;
using System.Threading.Tasks;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces;

/// <summary>
/// Service contract for generating, dispatching, verifying, and associating one-time passwords (OTPs).
/// </summary>
public interface IOtpService
{
    /// <summary>
    /// Requests and dispatches an OTP for the specified destination, channel, and purpose.
    /// </summary>
    /// <param name="request">The internal OTP request containing destination, channel, and purpose.</param>
    Task<Result<OtpResponseDto>> Request(RequestOtpDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests and dispatches a change-password email OTP for an authenticated user.
    /// </summary>
    /// <param name="userId">The authenticated user's identifier.</param>
    Task<Result<OtpResponseDto>> RequestChangePasswordOtp(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies and consumes an OTP code for the specified destination, channel, and purpose.
    /// </summary>
    /// <param name="request">The verification request containing destination, channel, purpose, and code.</param>
    /// <returns>A result containing the verified OTP record identifier on success.</returns>
    Task<Result<long>> Verify(VerifyOtpDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Associates a verified OTP record with a newly created user account when not already linked.
    /// </summary>
    /// <param name="otpId">The verified OTP record identifier.</param>
    /// <param name="userId">The user account identifier to link.</param>
    Task<Result> AttachUserAsync(long otpId, int userId, CancellationToken cancellationToken = default);
}
