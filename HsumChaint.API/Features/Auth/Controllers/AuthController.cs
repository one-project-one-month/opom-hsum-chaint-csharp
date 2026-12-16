using System.Threading;
using System.Threading.Tasks;
using HsumChaint.API.Extensions;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HsumChaint.API.Features.Auth.Controllers;

/// <summary>
/// HTTP entry point for authentication, registration, login mode, and password management endpoints.
/// </summary>
[Route("api/v1/[controller]/")]
[ApiController]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ILoginModeService _loginModeService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthController"/> class.
    /// </summary>
    public AuthController(
        IAuthService authService,
        ILoginModeService loginModeService)
    {
        _authService = authService;
        _loginModeService = loginModeService;
    }

    #region Register

    /// <summary>
    /// Requests a registration verification OTP for the specified public destination.
    /// </summary>
    [HttpPost("register/request-otp")]
    public async Task<IActionResult> RequestRegisterOtp([FromBody] PublicOtpRequestDto request, CancellationToken cancellationToken)
    {
        var result = await _authService.RequestRegisterOtp(request, cancellationToken);
        return result.ToActionResult();
    }

    /// <summary>
    /// Registers a new monk account.
    /// </summary>
    [HttpPost("register/monk")]
    public async Task<IActionResult> RegisterMonk([FromBody] RegisterMonkRequestDto reqModel, CancellationToken cancellationToken)
    {
        var registerResponse = await _authService.RegisterMonk(reqModel, cancellationToken);
        return registerResponse.ToActionResult();
    }

    /// <summary>
    /// Registers a new donor account.
    /// </summary>
    [HttpPost("register/donor")]
    public async Task<IActionResult> RegisterDonor([FromBody] RegisterDonorRequestDto reqModel, CancellationToken cancellationToken)
    {
        var registerResponse = await _authService.RegisterDonor(reqModel, cancellationToken);
        return registerResponse.ToActionResult();
    }

    #endregion

    #region LoginMode

    /// <summary>
    /// Returns the public configuration for the currently active login mode.
    /// </summary>
    [HttpGet("login-mode")]
    public async Task<IActionResult> LoginMode(CancellationToken cancellationToken)
    {
        var mode = await _loginModeService.GetActiveMode(cancellationToken);
        if (mode.IsFailure || mode.Data is null)
        {
            return mode.ToActionResult();
        }

        return Result<PublicLoginConfigurationDto>.Success(new PublicLoginConfigurationDto(
            mode.Data.Code,
            mode.Data.RequirePhoneVerification,
            mode.Data.RequireEmailVerification)).ToActionResult();
    }

    #endregion

    #region Login

    /// <summary>
    /// Authenticates a user and returns access and refresh tokens.
    /// </summary>
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequestDto reqModel, CancellationToken cancellationToken)
    {
        var loginResponse = await _authService.Login(reqModel, cancellationToken);
        return loginResponse.ToActionResult();
    }

    #endregion

    #region RefreshToken

    /// <summary>
    /// Refreshes access and refresh tokens using a valid refresh token.
    /// </summary>
    [HttpPost("refresh-token")]
    public async Task<IActionResult> RefreshToken(RefreshTokenRequestDto reqModel, CancellationToken cancellationToken)
    {
        var refreshTokenResponse = await _authService.RefreshTokens(reqModel, cancellationToken);
        return refreshTokenResponse.ToActionResult();
    }

    #endregion

    #region Logout

    /// <summary>
    /// Logs out the current user session and revokes active refresh tokens.
    /// </summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequestDto? request, CancellationToken cancellationToken)
    {
        var userId = User.GetCurrentUserId();
        var result = await _authService.Logout(userId, request?.RefreshToken, cancellationToken);
        return result.ToActionResult();
    }

    #endregion

    #region ForgotPassword & ResetPassword

    /// <summary>
    /// Requests a password-reset OTP for the specified public destination.
    /// </summary>
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] PublicOtpRequestDto request, CancellationToken cancellationToken)
    {
        var result = await _authService.ForgotPassword(request, cancellationToken);
        return result.ToActionResult();
    }

    /// <summary>
    /// Resets a user's password using a verified password-reset OTP.
    /// </summary>
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto request, CancellationToken cancellationToken)
    {
        var result = await _authService.ResetPassword(request, cancellationToken);
        return result.ToActionResult();
    }

    #endregion

    #region ChangePassword

    /// <summary>
    /// Requests a change-password OTP for the currently authenticated user.
    /// </summary>
    [Authorize]
    [HttpPost("change-password/request-otp")]
    public async Task<IActionResult> RequestChangePasswordOtp(CancellationToken cancellationToken)
    {
        var userId = User.GetCurrentUserId();
        if (!userId.HasValue)
        {
            return Unauthorized();
        }

        var result = await _authService.RequestChangePasswordOtp(userId.Value, cancellationToken);
        return result.ToActionResult();
    }

    /// <summary>
    /// Changes the authenticated user's password after verifying current password and OTP.
    /// </summary>
    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestDto request, CancellationToken cancellationToken)
    {
        var userId = User.GetCurrentUserId();
        if (!userId.HasValue)
        {
            return Unauthorized();
        }

        var result = await _authService.ChangePassword(userId.Value, request, cancellationToken);
        return result.ToActionResult();
    }

    #endregion
}
