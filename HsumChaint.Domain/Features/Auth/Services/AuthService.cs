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
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using UserEntity = HsumChaint.Database.Models.User;

namespace HsumChaint.Domain.Features.Auth.Services;

/// <summary>
/// Domain service orchestrating authentication, registration, password management, and delegated OTP flows.
/// </summary>
public class AuthService : IAuthService
{
    private readonly AppDbContext _dbContext;
    private readonly IPasswordHasher<UserEntity> _passwordHasher;
    private readonly JwtOptions _jwtOptions;
    private readonly IRolePermissionService _rolePermissionService;
    private readonly ILoginModeService _loginModeService;
    private readonly IOtpService _otpService;
    private readonly AuthValidationPolicy _validationPolicy;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthService"/> class.
    /// </summary>
    public AuthService(
        AppDbContext dbContext,
        IPasswordHasher<UserEntity> passwordHasher,
        IOptions<JwtOptions> jwtOptions,
        IRolePermissionService rolePermissionService,
        ILoginModeService loginModeService,
        IOtpService otpService,
        AuthValidationPolicy validationPolicy)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _jwtOptions = jwtOptions.Value;
        _rolePermissionService = rolePermissionService;
        _loginModeService = loginModeService;
        _otpService = otpService;
        _validationPolicy = validationPolicy;
    }

    #region Request OTP

    /// <inheritdoc />
    public Task<Result<OtpResponseDto>> RequestRegisterOtp(PublicOtpRequestDto request, CancellationToken cancellationToken = default)
    {
        return _otpService.Request(new RequestOtpDto
        {
            Destination = request.Destination,
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<OtpResponseDto>> ForgotPassword(PublicOtpRequestDto request, CancellationToken cancellationToken = default)
    {
        return _otpService.Request(new RequestOtpDto
        {
            Destination = request.Destination,
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.ResetPassword
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<OtpResponseDto>> RequestChangePasswordOtp(int userId, CancellationToken cancellationToken = default)
    {
        return _otpService.RequestChangePasswordOtp(userId, cancellationToken);
    }

    #endregion

    #region Register Monk
    public async Task<Result<LoginResponseDto>> RegisterMonk(RegisterMonkRequestDto reqModel, CancellationToken cancellationToken = default)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode(cancellationToken);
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

            var selectedRole = await GetActiveRoleAsync(SystemRoles.MonkId, cancellationToken);
            if (selectedRole is null)
            {
                return Result<LoginResponseDto>.Failure("Role not found.");
            }

            var existingUser = await FindExistingUserAsync(reqModel.PhoneNumber, reqModel.Email, cancellationToken);
            if (existingUser is not null)
            {
                return Result<LoginResponseDto>.Failure("A user with this information already exists.");
            }

            await using var tx = await BeginRelationalTransactionAsync(cancellationToken);

            var otpResult = await VerifyRegisterOtp(reqModel.Email, reqModel.Otp, mode, cancellationToken);
            if (otpResult.IsFailure)
            {
                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                return Result<LoginResponseDto>.Failure(otpResult.Message);
            }

            var registerUser = await CreateUserAsync(
                reqModel.Name,
                reqModel.PhoneNumber,
                reqModel.Password,
                reqModel.Email,
                reqModel.ContactPhoneNumber,
                selectedRole.Id,
                cancellationToken);

            await CreateMonkProfileAsync(registerUser.Id, reqModel.MonasteryName, reqModel.MonasteryAddress, cancellationToken);

            if (otpResult.Data.HasValue)
            {
                var attachResult = await _otpService.AttachUserAsync(otpResult.Data.Value, registerUser.Id, cancellationToken);
                if (attachResult.IsFailure)
                {
                    return Result<LoginResponseDto>.Failure(attachResult.Message);
                }
            }

            var permissions = await _rolePermissionService.GetUserPermissions(registerUser.Id, cancellationToken);
            string token = _jwtOptions.GenerateJwtToken(registerUser.Id, registerUser.PhoneNumber ?? registerUser.Email!, selectedRole.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = registerUser.Id }, cancellationToken);

            if (tx is not null)
            {
                await tx.CommitAsync(cancellationToken);
            }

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
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region Register Donor

    public async Task<Result<LoginResponseDto>> RegisterDonor(RegisterDonorRequestDto reqModel, CancellationToken cancellationToken = default)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode(cancellationToken);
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

            var selectedRole = await GetActiveRoleAsync(SystemRoles.DonorId, cancellationToken);
            if (selectedRole is null)
            {
                return Result<LoginResponseDto>.Failure("Role not found.");
            }

            var existingUser = await FindExistingUserAsync(reqModel.PhoneNumber, reqModel.Email, cancellationToken);
            if (existingUser is not null)
            {
                return Result<LoginResponseDto>.Failure("A user with this information already exists.");
            }

            await using var tx = await BeginRelationalTransactionAsync(cancellationToken);

            var otpResult = await VerifyRegisterOtp(reqModel.Email, reqModel.Otp, mode, cancellationToken);
            if (otpResult.IsFailure)
            {
                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                return Result<LoginResponseDto>.Failure(otpResult.Message);
            }

            var registerUser = await CreateUserAsync(
                reqModel.Name,
                reqModel.PhoneNumber,
                reqModel.Password,
                reqModel.Email,
                reqModel.ContactPhoneNumber,
                selectedRole.Id,
                cancellationToken);

            if (otpResult.Data.HasValue)
            {
                var attachResult = await _otpService.AttachUserAsync(otpResult.Data.Value, registerUser.Id, cancellationToken);
                if (attachResult.IsFailure)
                {
                    return Result<LoginResponseDto>.Failure(attachResult.Message);
                }
            }

            var permissions = await _rolePermissionService.GetUserPermissions(registerUser.Id, cancellationToken);
            string token = _jwtOptions.GenerateJwtToken(registerUser.Id, registerUser.PhoneNumber ?? registerUser.Email!, selectedRole.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = registerUser.Id }, cancellationToken);

            if (tx is not null)
            {
                await tx.CommitAsync(cancellationToken);
            }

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
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region Admin Create User
    public async Task<Result<LoginResponseDto>> AdminCreateUser(AdminCreateUserRequestDto reqModel, CancellationToken cancellationToken = default)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode(cancellationToken);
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

            var selectedRole = await GetActiveRoleAsync(reqModel.RoleId, cancellationToken);
            if (selectedRole is null)
            {
                return Result<LoginResponseDto>.Failure("Role not found.");
            }

            var existingUser = await FindExistingUserAsync(reqModel.PhoneNumber, reqModel.Email, cancellationToken);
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
                selectedRole.Id,
                cancellationToken);

            if (selectedRole.Id == SystemRoles.MonkId)
            {
                await CreateMonkProfileAsync(registerUser.Id, reqModel.MonasteryName, reqModel.MonasteryAddress, cancellationToken);
            }

            var permissions = await _rolePermissionService.GetUserPermissions(registerUser.Id, cancellationToken);
            string token = _jwtOptions.GenerateJwtToken(registerUser.Id, registerUser.PhoneNumber ?? registerUser.Email!, selectedRole.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = registerUser.Id }, cancellationToken);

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
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region Register Helpers

    private async Task<Role?> GetActiveRoleAsync(int roleId, CancellationToken cancellationToken)
    {
        return await _dbContext.Roles.FirstOrDefaultAsync(r => r.Id == roleId && !r.IsDeleted, cancellationToken);
    }

    private async Task<UserEntity?> FindExistingUserAsync(string? phoneNumber, string? email, CancellationToken cancellationToken)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(x => x.IsDeleted == false
            && ((phoneNumber != null && x.PhoneNumber == phoneNumber)
                || (email != null && x.Email == email)), cancellationToken);
    }

    /// <summary>
    /// Delegates registration OTP verification to <see cref="IOtpService"/> when the active login mode requires email verification.
    /// Returns the verified OTP identifier (to be linked to the new user), or null data when no verification is needed.
    /// </summary>
    private async Task<Result<long?>> VerifyRegisterOtp(string? email, string? otpCode, LoginModeDto mode, CancellationToken cancellationToken)
    {
        var requiresEmailVerification = mode.RequireEmailVerification && !string.IsNullOrWhiteSpace(email);
        if (!requiresEmailVerification)
        {
            return Result<long?>.Success(null);
        }

        var verifyResult = await _otpService.Verify(new VerifyOtpDto
        {
            Destination = email,
            Channel = OtpChannels.Email,
            Purpose = OtpPurposes.VerifyEmail,
            Code = otpCode
        }, cancellationToken);

        return verifyResult.IsSuccess
            ? Result<long?>.Success(verifyResult.Data)
            : Result<long?>.Failure(verifyResult.Message);
    }

    private async Task<IDbContextTransaction?> BeginRelationalTransactionAsync(CancellationToken cancellationToken)
    {
        return _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
    }

    private async Task<UserEntity> CreateUserAsync(
        string name,
        string? phoneNumber,
        string password,
        string? email,
        string? contactPhoneNumber,
        int roleId,
        CancellationToken cancellationToken)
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

        await _dbContext.Users.AddAsync(registerUser, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return registerUser;
    }

    private async Task CreateMonkProfileAsync(int userId, string? monasteryName, string? monasteryAddress, CancellationToken cancellationToken)
    {
        var monkProfile = await _dbContext.MonkProfiles.FirstOrDefaultAsync(m => m.UserId == userId, cancellationToken);
        if (monkProfile is null)
        {
            await _dbContext.MonkProfiles.AddAsync(new MonkProfile
            {
                UserId = userId,
                MonasteryName = monasteryName,
                MonasteryAddress = monasteryAddress,
            }, cancellationToken);
        }
        else
        {
            monkProfile.MonasteryName = monasteryName;
            monkProfile.MonasteryAddress = monasteryAddress;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    #endregion

    #region Login
    public async Task<Result<LoginResponseDto>> Login(LoginRequestDto reqModel, CancellationToken cancellationToken = default)
    {
        try
        {
            var modeResult = await _loginModeService.GetActiveMode(cancellationToken);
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
                .FirstOrDefaultAsync(x => x.IsDeleted == false && (isEmail ? x.Email == identifier : x.PhoneNumber == identifier), cancellationToken);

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

            var permissions = await _rolePermissionService.GetUserPermissions(existingUser.Id, cancellationToken);

            if ((isEmail && mode.RequireEmailVerification && existingUser.EmailVerifiedAt is null)
                || (!isEmail && mode.RequirePhoneVerification && existingUser.PhoneVerifiedAt is null))
            {
                return Result<LoginResponseDto>.Failure("Identifier verification is required.");
            }

            string token = _jwtOptions.GenerateJwtToken(existingUser.Id, existingUser.PhoneNumber ?? existingUser.Email!, existingUser.Role.Name, permissions);
            string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = existingUser.Id }, cancellationToken);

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
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<LoginResponseDto>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    #endregion

    #region ResetPassword

    public async Task<Result> ResetPassword(ResetPasswordRequestDto request, CancellationToken cancellationToken = default)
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

            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == email && u.IsDeleted == false, cancellationToken);
            if (user == null)
            {
                return Result.Failure("Invalid request or expired OTP.");
            }

            await using var tx = await BeginRelationalTransactionAsync(cancellationToken);

            var otpResult = await _otpService.Verify(new VerifyOtpDto
            {
                Destination = email,
                Channel = OtpChannels.Email,
                Purpose = OtpPurposes.ResetPassword,
                Code = otpCode
            }, cancellationToken);

            if (otpResult.IsFailure)
            {
                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                return Result.Failure(otpResult.Message);
            }

            var now = DateTime.UtcNow;
            user.Password = _passwordHasher.HashPasswordSafe(user, normalizedPassword);
            user.UpdatedAt = now;

            var activeTokens = await _dbContext.RefreshTokens
                .Where(r => r.UserId == user.Id && r.RevokedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var token in activeTokens)
            {
                token.RevokedAt = now;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            if (tx is not null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return Result.Success("Password reset successful. Please log in with your new password.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Failure($"Application layer err: {ex.Message}");
        }
    }

    #endregion

    #region ChangePassword

    public async Task<Result> ChangePassword(int userId, ChangePasswordRequestDto request, CancellationToken cancellationToken = default)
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

            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsDeleted == false, cancellationToken);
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

            await using var tx = await BeginRelationalTransactionAsync(cancellationToken);

            var otpResult = await _otpService.Verify(new VerifyOtpDto
            {
                Destination = user.Email,
                Channel = OtpChannels.Email,
                Purpose = OtpPurposes.ChangePassword,
                Code = otpCode
            }, cancellationToken);

            if (otpResult.IsFailure)
            {
                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                return Result.Failure(otpResult.Message);
            }

            var now = DateTime.UtcNow;
            user.Password = _passwordHasher.HashPasswordSafe(user, normalizedNewPassword);
            user.UpdatedAt = now;

            var activeTokens = await _dbContext.RefreshTokens
                .Where(r => r.UserId == user.Id && r.RevokedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var token in activeTokens)
            {
                token.RevokedAt = now;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            if (tx is not null)
            {
                await tx.CommitAsync(cancellationToken);
            }

            return Result.Success("Password changed successfully.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Failure($"Application layer err: {ex.Message}");
        }
    }

    #endregion

    #region RefreshTokens

    public async Task<Result<LoginResponseDto>> RefreshTokens(RefreshTokenRequestDto request, CancellationToken cancellationToken = default)
    {
        try
        {
            var isValidRefreshToken = await IsValidRefreshToken(request.UserId, request.RefreshToken, cancellationToken);

            if (isValidRefreshToken)
            {
                var existingUser = await _dbContext.Users.Include(u => u.Role)
                    .FirstOrDefaultAsync(x => x.Id == request.UserId && x.IsDeleted == false, cancellationToken);

                if (existingUser == null || existingUser.Role == null || existingUser.Role.IsDeleted)
                {
                    return Result<LoginResponseDto>.Failure("User not found");
                }

                var permissions = await _rolePermissionService.GetUserPermissions(existingUser.Id, cancellationToken);
                string token = _jwtOptions.GenerateJwtToken(existingUser.Id, existingUser.PhoneNumber ?? existingUser.Email!, existingUser.Role.Name, permissions);
                string refreshToken = await GenerateAndSaveRefreshToken(new GenerateRefreshTokenDto { UserId = existingUser.Id }, cancellationToken);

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
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<LoginResponseDto>.Failure($"application layer err: {ex.Message}");
        }
    }

    #endregion

    #region Logout

    /// <inheritdoc />
    public async Task<Result> Logout(int? userId, string? refreshToken, CancellationToken cancellationToken = default)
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
                    .FirstOrDefaultAsync(r => r.RefreshToken1 == hashedToken, cancellationToken);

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
                    .ToListAsync(cancellationToken);

                tokensToRevoke.AddRange(userTokens);
            }

            foreach (var token in tokensToRevoke)
            {
                token.RevokedAt = now;
            }

            if (tokensToRevoke.Count > 0)
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            return Result.Success("Logged out successfully.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Failure($"Application layer err: {ex.Message}");
        }
    }

    #endregion

    #region GenerateAndSaveRefreshToken

    /// <summary>
    /// Generates a new refresh token, hashes and persists it for the specified user, and returns the raw token.
    /// </summary>
    public async Task<string> GenerateAndSaveRefreshToken(GenerateRefreshTokenDto reqModel, CancellationToken cancellationToken = default)
    {
        var refreshToken = 32.GenerateRefreshToken();
        var hashedRefreshToken = refreshToken.HashToken();

        reqModel.ExpiresAt = DateTime.UtcNow.AddDays(7);

        var existingRefreshToken = await _dbContext.RefreshTokens
            .FirstOrDefaultAsync(x => x.UserId == reqModel.UserId, cancellationToken);

        if (existingRefreshToken == null)
        {
            await _dbContext.RefreshTokens.AddAsync(new RefreshToken
            {
                UserId = reqModel.UserId,
                TokenHash = hashedRefreshToken,
                ExpiresAt = reqModel.ExpiresAt,
                CreatedAt = DateTime.UtcNow
            }, cancellationToken);
        }
        else
        {
            existingRefreshToken.TokenHash = hashedRefreshToken;
            existingRefreshToken.ExpiresAt = reqModel.ExpiresAt;
            existingRefreshToken.RevokedAt = null;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return refreshToken;
    }

    #endregion

    #region IsValidRefreshToken

    private async Task<bool> IsValidRefreshToken(int userId, string refreshToken, CancellationToken cancellationToken)
    {
        if (!refreshToken.TryNormalizeRequiredString(out var normalizedRefreshToken))
        {
            return false;
        }

        var hashedRefreshToken = normalizedRefreshToken.HashToken();

        var tokenModel = await _dbContext.RefreshTokens
            .FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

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
