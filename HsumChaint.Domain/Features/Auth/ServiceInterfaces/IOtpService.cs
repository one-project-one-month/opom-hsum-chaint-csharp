using System.Threading.Tasks;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces;

/// <summary>
/// Service contract for generating, sending, and verifying one-time passwords (OTPs).
/// </summary>
public interface IOtpService
{
    /// <summary>
    /// Requests and dispatches an OTP for the specified destination, channel, and purpose.
    /// </summary>
    Task<Result<OtpResponseDto>> Request(RequestOtpDto request);

    /// <summary>
    /// Requests and dispatches a change-password email OTP for an authenticated user.
    /// </summary>
    Task<Result<OtpResponseDto>> RequestChangePasswordOtp(int userId);

    /// <summary>
    /// Verifies an OTP code for the specified destination, channel, and purpose.
    /// </summary>
    Task<Result> Verify(VerifyOtpDto request);
}
