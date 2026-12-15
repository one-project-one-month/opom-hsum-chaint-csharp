using System.Threading;
using System.Threading.Tasks;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces;

/// <summary>
/// Domain service contract for authentication, registration, password management, and OTP orchestration.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Authenticates a user and issues access and refresh tokens.
    /// </summary>
    Task<Result<LoginResponseDto>> Login(LoginRequestDto reqModel, CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests a registration verification OTP for the specified public destination.
    /// </summary>
    Task<Result<OtpResponseDto>> RequestRegisterOtp(PublicOtpRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers a new monk account and creates the associated monastery profile.
    /// </summary>
    Task<Result<LoginResponseDto>> RegisterMonk(RegisterMonkRequestDto reqModel, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers a new donor account.
    /// </summary>
    Task<Result<LoginResponseDto>> RegisterDonor(RegisterDonorRequestDto reqModel, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new user account as an administrator.
    /// </summary>
    Task<Result<LoginResponseDto>> AdminCreateUser(AdminCreateUserRequestDto reqModel, CancellationToken cancellationToken = default);

    /// <summary>
    /// Issues a new access and refresh token pair from a valid refresh token.
    /// </summary>
    Task<Result<LoginResponseDto>> RefreshTokens(RefreshTokenRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests a password-reset OTP for the specified public destination.
    /// </summary>
    Task<Result<OtpResponseDto>> ForgotPassword(PublicOtpRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resets a user's password using a valid password-reset OTP.
    /// </summary>
    Task<Result> ResetPassword(ResetPasswordRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests a change-password OTP for an authenticated user.
    /// </summary>
    Task<Result<OtpResponseDto>> RequestChangePasswordOtp(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes an authenticated user's password after validating the current password and OTP.
    /// </summary>
    Task<Result> ChangePassword(int userId, ChangePasswordRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the active refresh token(s) for the current session.
    /// </summary>
    Task<Result> Logout(int? userId, string? refreshToken, CancellationToken cancellationToken = default);
}
