using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Domain.Features.Auth.Validation;
using HsumChaint.Domain.Features.RolePermission.ServiceInterfaces;
using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;
using HsumChaint.Shared.Configuration;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UserEntity = HsumChaint.Database.Models.User;

namespace HsumChaint.Domain.Features.Auth.Services;

public class AuthService : IAuthService
{
    private readonly AppDbContext _dbContext;
    private readonly IPasswordHasher<UserEntity> _passwordHasher;
    private readonly JwtOptions _jwtOptions;
    private readonly IRolePermissionService _rolePermissionService;
    private readonly ILoginModeService _loginModeService;
    private readonly IPasswordHasher<OtpCode> _otpHasher;
    private readonly AuthValidationPolicy _validationPolicy;

    public AuthService(
        AppDbContext dbContext,
        IPasswordHasher<UserEntity> passwordHasher,
        IOptions<JwtOptions> jwtOptions,
        IRolePermissionService rolePermissionService,
        ILoginModeService loginModeService,
        IPasswordHasher<OtpCode> otpHasher,
        AuthValidationPolicy validationPolicy)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _jwtOptions = jwtOptions.Value;
        _rolePermissionService = rolePermissionService;
        _loginModeService = loginModeService;
        _otpHasher = otpHasher;
        _validationPolicy = validationPolicy;
    }

    #region Register Monk
    public async Task<Result<LoginResponseDto>> RegisterMonk(RegisterMonkRequestDto reqModel)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode();
            if (modeResult.IsFailure || modeResult.Data is null)
            {
                return Result<LoginResponseDto>.Failure(modeResult.Message);
            }

            var mode = ToLoginModeDto(modeResult.Data);
            var validationResult = _validationPolicy.ValidateMonkRegister(reqModel, mode);
            if (validationResult.IsFailure)
            {
                return Result<LoginResponseDto>.Failure(validationResult.Message);
            }

            var selectedRole = await GetActiveRoleAsync(SystemRoles.MonkId);
            if (selectedRole is null)
            {
                return Result<LoginResponseDto>.Failure("Role not found.");
            }

            var existingUser = await FindExistingUserAsync(reqModel.PhoneNumber, reqModel.Email);
            if (existingUser is not null)
            {
                return Result<LoginResponseDto>.Failure("A user with this information already exists.");
            }

            var otpResult = await VerifyRegisterOtp(reqModel.Email, reqModel.Otp, mode);
            if (otpResult.IsFailure)
            {
                return Result<LoginResponseDto>.Failure(otpResult.Message);
            }

            var registerUser = await CreateUserAsync(
                reqModel.Name,
                reqModel.PhoneNumber,
                reqModel.Password,
                reqModel.Email,
                reqModel.ContactPhoneNumber,
                selectedRole.Id);

            await CreateMonkProfileAsync(registerUser.Id, reqModel.MonasteryName, reqModel.MonasteryAddress);

            var verifiedOtp = otpResult.Data;
            if (verifiedOtp is not null && verifiedOtp.UserId is null)
            {
                verifiedOtp.UserId = registerUser.Id;
                await _dbContext.SaveChangesAsync();
            }

            var permissions = await _rolePermissionService.GetUserPermissions(registerUser.Id);
            string token = _jwtOptions.GenerateJwtToken(registerUser.Id, registerUser.PhoneNumber ?? registerUser.Email!, selectedRole.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = registerUser.Id });

            return Result<LoginResponseDto>.Success(new LoginResponseDto
            {
                AccessToken = token,
                RoleId = registerUser.RoleId,
                RoleName = selectedRole.Name,
                Permissions = permissions,
                ID = registerUser.Id,
                RefreshToken = refreshToken
            }, "Register Successful");
        }
        catch (Exception ex)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region Register Donor

    public async Task<Result<LoginResponseDto>> RegisterDonor(RegisterDonorRequestDto reqModel)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode();
            if (modeResult.IsFailure || modeResult.Data is null)
            {
                return Result<LoginResponseDto>.Failure(modeResult.Message);
            }

            var mode = ToLoginModeDto(modeResult.Data);
            var validationResult = _validationPolicy.ValidateDonorRegister(reqModel, mode);
            if (validationResult.IsFailure)
            {
                return Result<LoginResponseDto>.Failure(validationResult.Message);
            }

            var selectedRole = await GetActiveRoleAsync(SystemRoles.DonorId);
            if (selectedRole is null)
            {
                return Result<LoginResponseDto>.Failure("Role not found.");
            }

            var existingUser = await FindExistingUserAsync(reqModel.PhoneNumber, reqModel.Email);
            if (existingUser is not null)
            {
                return Result<LoginResponseDto>.Failure("A user with this information already exists.");
            }

            var otpResult = await VerifyRegisterOtp(reqModel.Email, reqModel.Otp, mode);
            if (otpResult.IsFailure)
            {
                return Result<LoginResponseDto>.Failure(otpResult.Message);
            }

            var registerUser = await CreateUserAsync(
                reqModel.Name,
                reqModel.PhoneNumber,
                reqModel.Password,
                reqModel.Email,
                reqModel.ContactPhoneNumber,
                selectedRole.Id);

            var verifiedOtp = otpResult.Data;
            if (verifiedOtp is not null && verifiedOtp.UserId is null)
            {
                verifiedOtp.UserId = registerUser.Id;
                await _dbContext.SaveChangesAsync();
            }

            var permissions = await _rolePermissionService.GetUserPermissions(registerUser.Id);
            string token = _jwtOptions.GenerateJwtToken(registerUser.Id, registerUser.PhoneNumber ?? registerUser.Email!, selectedRole.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = registerUser.Id });

            return Result<LoginResponseDto>.Success(new LoginResponseDto
            {
                AccessToken = token,
                RoleId = registerUser.RoleId,
                RoleName = selectedRole.Name,
                Permissions = permissions,
                ID = registerUser.Id,
                RefreshToken = refreshToken
            }, "Register Successful");
        }
        catch (Exception ex)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region Admin Create User
    public async Task<Result<LoginResponseDto>> AdminCreateUser(AdminCreateUserRequestDto reqModel)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode();
            if (modeResult.IsFailure || modeResult.Data is null)
            {
                return Result<LoginResponseDto>.Failure(modeResult.Message);
            }

            var mode = ToLoginModeDto(modeResult.Data);
            var validationResult = _validationPolicy.ValidateAdminCreateUser(reqModel, mode);
            if (validationResult.IsFailure)
            {
                return Result<LoginResponseDto>.Failure(validationResult.Message);
            }

            var selectedRole = await GetActiveRoleAsync(reqModel.RoleId);
            if (selectedRole is null)
            {
                return Result<LoginResponseDto>.Failure("Role not found.");
            }

            var existingUser = await FindExistingUserAsync(reqModel.PhoneNumber, reqModel.Email);
            if (existingUser is not null)
            {
                return Result<LoginResponseDto>.Failure("A user with this information already exists.");
            }

            var registerUser = await CreateUserAsync(
                reqModel.Name,
                reqModel.PhoneNumber,
                reqModel.Password,
                reqModel.Email,
                reqModel.ContactPhoneNumber,
                selectedRole.Id);

            if (selectedRole.Id == SystemRoles.MonkId)
            {
                await CreateMonkProfileAsync(registerUser.Id, reqModel.MonasteryName, reqModel.MonasteryAddress);
            }

            var permissions = await _rolePermissionService.GetUserPermissions(registerUser.Id);
            string token = _jwtOptions.GenerateJwtToken(registerUser.Id, registerUser.PhoneNumber ?? registerUser.Email!, selectedRole.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = registerUser.Id });

            return Result<LoginResponseDto>.Success(new LoginResponseDto
            {
                AccessToken = token,
                RoleId = registerUser.RoleId,
                RoleName = selectedRole.Name,
                Permissions = permissions,
                ID = registerUser.Id,
                RefreshToken = refreshToken
            }, "Register Successful");
        }
        catch (Exception ex)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region Register Helpers

    private async Task<Role?> GetActiveRoleAsync(int roleId)
    {
        return await _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == roleId && !r.IsDeleted);
    }

    private async Task<UserEntity?> FindExistingUserAsync(string? phoneNumber, string? email)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(x => x.IsDeleted == false
            && ((phoneNumber != null && x.PhoneNumber == phoneNumber)
                || (email != null && x.Email == email)));
    }

    /// <summary>
    /// Verifies the registration OTP when the active login mode requires email verification.
    /// Returns the consumed OTP (to be linked to the new user), or null data when no verification is needed.
    /// </summary>
    private async Task<Result<OtpCode?>> VerifyRegisterOtp(string? email, string? otpCode, LoginModeDto mode)
    {
        var requiresEmailVerification = mode.RequireEmailVerification && !string.IsNullOrWhiteSpace(email);
        if (!requiresEmailVerification)
        {
            return Result<OtpCode?>.Success(null);
        }

        if (string.IsNullOrWhiteSpace(otpCode) || otpCode.Length < 6)
        {
            return Result<OtpCode?>.Failure("Invalid or expired OTP.");
        }

        var now = DateTime.UtcNow;
        var otp = await _dbContext.OtpCodes
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(x => x.Destination == email && x.Channel == OtpChannels.Email && x.Purpose == OtpPurposes.VerifyEmail);

        if (otp is null || otp.IsUsed || otp.RevokedAt is not null || otp.ExpiresAt <= now || otp.FailedAttemptCount >= otp.MaxAttemptCount)
        {
            return Result<OtpCode?>.Failure("Invalid or expired OTP.");
        }

        if (_otpHasher.VerifyHashedPassword(otp, otp.CodeHash, otpCode) == PasswordVerificationResult.Failed)
        {
            otp.FailedAttemptCount++;
            if (otp.FailedAttemptCount >= otp.MaxAttemptCount)
            {
                otp.RevokedAt = now;
            }

            await _dbContext.SaveChangesAsync();
            return Result<OtpCode?>.Failure("Invalid or expired OTP.");
        }

        otp.IsUsed = true;
        otp.UsedAt = now;
        return Result<OtpCode?>.Success(otp);
    }

    private async Task<UserEntity> CreateUserAsync(
        string name,
        string? phoneNumber,
        string password,
        string? email,
        string? contactPhoneNumber,
        int roleId)
    {
        var now = DateTime.UtcNow;
        var registerUser = new UserEntity
        {
            Name = name,
            PhoneNumber = phoneNumber,
            Password = _passwordHasher.HashPasswordSafe(new UserEntity(), password),
            RoleId = roleId,
            Email = email,
            ContactPhoneNumber = contactPhoneNumber,
            CreatedAt = now,
            // Email is either verified by the OTP step above or verification is not required by the login mode.
            EmailVerifiedAt = email is not null ? now : null,
            IsDeleted = false
        };

        await _dbContext.Users.AddAsync(registerUser);
        await _dbContext.SaveChangesAsync();
        return registerUser;
    }

    private async Task CreateMonkProfileAsync(int userId, string? monasteryName, string? monasteryAddress)
    {
        var monkProfile = await _dbContext.MonkProfiles.FirstOrDefaultAsync(m => m.UserId == userId);
        if (monkProfile is null)
        {
            await _dbContext.MonkProfiles.AddAsync(new MonkProfile
            {
                UserId = userId,
                MonasteryName = monasteryName,
                MonasteryAddress = monasteryAddress,
            });
        }
        else
        {
            monkProfile.MonasteryName = monasteryName;
            monkProfile.MonasteryAddress = monasteryAddress;
        }

        await _dbContext.SaveChangesAsync();
    }

    #endregion

    #region Login
    public async Task<Result<LoginResponseDto>> Login(LoginRequestDto reqModel)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode();
            if (modeResult.IsFailure || modeResult.Data is null)
            {
                return Result<LoginResponseDto>.Failure(modeResult.Message);
            }

            var mode = ToLoginModeDto(modeResult.Data);
            var validationResult = _validationPolicy.ValidateLogin(
                reqModel,
                mode,
                out var identifier,
                out var isEmail,
                out var legacyPhoneNumberProvided);

            if (validationResult.IsFailure)
            {
                return Result<LoginResponseDto>.Failure(validationResult.Message);
            }

            var existingUser = await _dbContext.Users.Include(u => u.Role)
                .FirstOrDefaultAsync(x => x.IsDeleted == false && (isEmail ? x.Email == identifier : x.PhoneNumber == identifier));

            if (existingUser == null || existingUser.Role == null || existingUser.Role.IsDeleted)
            {
                return Result<LoginResponseDto>.Failure(AuthValidationPolicy.GetInvalidCredentialsMessage(identifier, legacyPhoneNumberProvided));
            }

            UserEntity user = new UserEntity();
            if (_passwordHasher.VerifyPasswordSafe(user, existingUser.Password, reqModel.Password)
                == PasswordVerificationResult.Failed)
            {
                return Result<LoginResponseDto>.Failure(AuthValidationPolicy.GetInvalidCredentialsMessage(identifier, legacyPhoneNumberProvided));
            }

            var permissions = await _rolePermissionService.GetUserPermissions(existingUser.Id);

            if ((isEmail && mode.RequireEmailVerification && existingUser.EmailVerifiedAt is null)
                || (!isEmail && mode.RequirePhoneVerification && existingUser.PhoneVerifiedAt is null))
            {
                return Result<LoginResponseDto>.Failure("Identifier verification is required.");
            }

            string token = _jwtOptions.GenerateJwtToken(existingUser.Id, existingUser.PhoneNumber ?? existingUser.Email!, existingUser.Role.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = existingUser.Id });

            return Result<LoginResponseDto>.Success(new LoginResponseDto
            {
                AccessToken = token,
                RoleId = existingUser.RoleId,
                RoleName = existingUser.Role.Name,
                Permissions = permissions,
                ID = existingUser.Id,
                RefreshToken = refreshToken
            }, "Login Successful");
        }
        catch (Exception ex)
        {
            return Result<LoginResponseDto>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    #endregion

    #region ResetPassword

    public async Task<Result> ResetPassword(ResetPasswordRequestDto request)
    {
        try
        {
            var validationResult = _validationPolicy.ValidateResetPassword(
                request,
                out var email,
                out var otpCode,
                out var normalizedPassword);

            if (validationResult.IsFailure)
            {
                return validationResult;
            }

            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == email && u.IsDeleted == false);
            if (user == null)
            {
                return Result.Failure("Invalid request or expired OTP.");
            }

            var now = DateTime.UtcNow;
            var otp = await _dbContext.OtpCodes
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(x => x.Destination == email && x.Channel == OtpChannels.Email && x.Purpose == OtpPurposes.ResetPassword);

            if (otp == null || otp.IsUsed || otp.RevokedAt != null || otp.ExpiresAt <= now || otp.FailedAttemptCount >= otp.MaxAttemptCount)
            {
                return Result.Failure("Invalid or expired OTP.");
            }

            if (_otpHasher.VerifyHashedPassword(otp, otp.CodeHash, otpCode) == PasswordVerificationResult.Failed)
            {
                otp.FailedAttemptCount++;
                if (otp.FailedAttemptCount >= otp.MaxAttemptCount)
                {
                    otp.RevokedAt = now;
                }
                await _dbContext.SaveChangesAsync();
                return Result.Failure("Invalid or expired OTP.");
            }

            otp.IsUsed = true;
            otp.UsedAt = now;

            user.Password = _passwordHasher.HashPasswordSafe(user, normalizedPassword);
            user.UpdatedAt = now;

            var activeTokens = await _dbContext.RefreshTokens
                .Where(r => r.UserId == user.Id && r.RevokedAt == null)
                .ToListAsync();
            foreach (var token in activeTokens)
            {
                token.RevokedAt = now;
            }

            await _dbContext.SaveChangesAsync();

            return Result.Success("Password reset successful. Please log in with your new password.");
        }
        catch (Exception ex)
        {
            return Result.Failure($"Application layer err: {ex.Message}");
        }
    }

    #endregion

    #region ChangePassword

    public async Task<Result> ChangePassword(int userId, ChangePasswordRequestDto request)
    {
        try
        {
            var validationResult = _validationPolicy.ValidateChangePassword(
                request,
                out var otpCode,
                out var normalizedNewPassword);

            if (validationResult.IsFailure)
            {
                return validationResult;
            }

            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsDeleted == false);
            if (user == null)
            {
                return Result.Failure("User not found.");
            }

            if (_passwordHasher.VerifyPasswordSafe(user, user.Password, request.CurrentPassword) == PasswordVerificationResult.Failed)
            {
                return Result.Failure("Current password is incorrect.");
            }

            if (string.IsNullOrWhiteSpace(user.Email))
            {
                return Result.Failure("User does not have a registered email address for verification.");
            }

            var now = DateTime.UtcNow;
            var otp = await _dbContext.OtpCodes
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(x => x.Destination == user.Email && x.Channel == OtpChannels.Email && x.Purpose == OtpPurposes.ChangePassword);

            if (otp == null || otp.IsUsed || otp.RevokedAt != null || otp.ExpiresAt <= now || otp.FailedAttemptCount >= otp.MaxAttemptCount)
            {
                return Result.Failure("Invalid or expired OTP.");
            }

            if (_otpHasher.VerifyHashedPassword(otp, otp.CodeHash, otpCode) == PasswordVerificationResult.Failed)
            {
                otp.FailedAttemptCount++;
                if (otp.FailedAttemptCount >= otp.MaxAttemptCount)
                {
                    otp.RevokedAt = now;
                }
                await _dbContext.SaveChangesAsync();
                return Result.Failure("Invalid or expired OTP.");
            }

            otp.IsUsed = true;
            otp.UsedAt = now;

            user.Password = _passwordHasher.HashPasswordSafe(user, normalizedNewPassword);
            user.UpdatedAt = now;

            var activeTokens = await _dbContext.RefreshTokens
                .Where(r => r.UserId == user.Id && r.RevokedAt == null)
                .ToListAsync();
            foreach (var token in activeTokens)
            {
                token.RevokedAt = now;
            }

            await _dbContext.SaveChangesAsync();

            return Result.Success("Password changed successfully.");
        }
        catch (Exception ex)
        {
            return Result.Failure($"Application layer err: {ex.Message}");
        }
    }

    #endregion

    #region RefreshTokens

    public async Task<Result<LoginResponseDto>> RefreshTokens(RefreshTokenRequestDto request)
    {
        try
        {
            var isValidRefreshToken = await IsValidRefreshToken(request.UserId, request.RefreshToken);

            if (isValidRefreshToken)
            {
                var existingUser = await _dbContext.Users.Include(u => u.Role)
                    .FirstOrDefaultAsync(x => x.Id == request.UserId && x.IsDeleted == false);

                if (existingUser == null || existingUser.Role == null || existingUser.Role.IsDeleted)
                {
                    return Result<LoginResponseDto>.Failure("User not found");
                }

                var permissions = await _rolePermissionService.GetUserPermissions(existingUser.Id);
                string token = _jwtOptions.GenerateJwtToken(existingUser.Id, existingUser.PhoneNumber ?? existingUser.Email!, existingUser.Role.Name, permissions);
                string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = existingUser.Id });

                return Result<LoginResponseDto>.Success(new LoginResponseDto
                {
                    AccessToken = token,
                    RoleId = existingUser.RoleId,
                    RoleName = existingUser.Role.Name,
                    Permissions = permissions,
                    ID = existingUser.Id,
                    RefreshToken = refreshToken
                }, "Successful");
            }
            else
            {
                return Result<LoginResponseDto>.Failure("Invalid or expired Refresh Token");
            }
        }
        catch (Exception ex)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message}");
        }
    }

    #endregion

    #region Logout

    /// <inheritdoc />
    public async Task<Result> Logout(int? userId, string? refreshToken)
    {
        try
        {
            int? targetUserId = userId is > 0 ? userId : null;
            var hasRefreshToken = refreshToken.TryNormalizeRequiredString(out var normalizedRefreshToken);

            if (!targetUserId.HasValue && !hasRefreshToken)
            {
                return Result.Failure("User session or refresh token is required to logout.");
            }

            var now = DateTime.UtcNow;
            var tokensToRevoke = new List<RefreshToken>();

            if (hasRefreshToken)
            {
                var hashedToken = normalizedRefreshToken.HashToken();
                var tokenByHash = await _dbContext.RefreshTokens
                    .FirstOrDefaultAsync(r => r.RefreshToken1 == hashedToken);

                if (tokenByHash != null)
                {
                    if (targetUserId.HasValue && tokenByHash.UserId != targetUserId.Value)
                    {
                        return Result.Failure("Invalid refresh token for current user.");
                    }

                    if (tokenByHash.RevokedAt == null)
                    {
                        tokensToRevoke.Add(tokenByHash);
                    }
                }
            }
            else if (targetUserId.HasValue)
            {
                var uid = targetUserId.Value;
                var userTokens = await _dbContext.RefreshTokens
                    .Where(r => r.UserId == uid && r.RevokedAt == null)
                    .ToListAsync();

                tokensToRevoke.AddRange(userTokens);
            }

            foreach (var token in tokensToRevoke)
            {
                token.RevokedAt = now;
            }

            if (tokensToRevoke.Count > 0)
            {
                await _dbContext.SaveChangesAsync();
            }

            return Result.Success("Logged out successfully.");
        }
        catch (Exception ex)
        {
            return Result.Failure($"Application layer err: {ex.Message}");
        }
    }

    #endregion

    #region GenerateAndSaveRefreshToken

    /// <summary>
    /// Generates a new refresh token, hashes and persists it for the specified user, and returns the raw token.
    /// </summary>
    public async Task<string> GenerateAndSaveRefreshToken(GenerateRefreshTokenDto reqModel)
    {
        var refreshToken = 32.GenerateRefreshToken();
        var hashedRefreshToken = refreshToken.HashToken();

        reqModel.ExpiresAt = DateTime.UtcNow.AddDays(7);

        var existingRefreshToken = await _dbContext.RefreshTokens
            .FirstOrDefaultAsync(x => x.UserId == reqModel.UserId);

        if (existingRefreshToken == null)
        {
            await _dbContext.RefreshTokens.AddAsync(new RefreshToken
            {
                UserId = reqModel.UserId,
                TokenHash = hashedRefreshToken,
                ExpiresAt = reqModel.ExpiresAt,
                CreatedAt = DateTime.UtcNow
            });
        }
        else
        {
            existingRefreshToken.TokenHash = hashedRefreshToken;
            existingRefreshToken.ExpiresAt = reqModel.ExpiresAt;
            existingRefreshToken.RevokedAt = null;
        }

        await _dbContext.SaveChangesAsync();

        return refreshToken;
    }

    #endregion

    #region IsValidRefreshToken

    private async Task<bool> IsValidRefreshToken(int userId, string refreshToken)
    {
        if (!refreshToken.TryNormalizeRequiredString(out var normalizedRefreshToken))
        {
            return false;
        }

        var hashedRefreshToken = normalizedRefreshToken.HashToken();

        var tokenModel = await _dbContext.RefreshTokens
            .FirstOrDefaultAsync(x => x.UserId == userId);

        if (tokenModel == null || tokenModel.TokenHash != hashedRefreshToken || tokenModel.ExpiresAt <= DateTime.UtcNow || tokenModel.RevokedAt != null)
        {
            return false;
        }

        return true;
    }

    private static LoginModeDto ToLoginModeDto(LoginMode mode) =>
        new(
            mode.Code,
            mode.DisplayName,
            mode.IsActive,
            mode.RequirePhoneVerification,
            mode.RequireEmailVerification);

    #endregion
}
