using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Configuration;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.Events;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Shared;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HsumChaint.Domain.Features.Auth.Services;

/// <summary>
/// Centralized service owning all OTP generation, hashing, cooldown enforcement, delivery strategy dispatch, verification, attempt tracking, revocation, and user linkage.
/// </summary>
public class OtpService : IOtpService
{
    private readonly AppDbContext _context;
    private readonly ILoginModeService _loginModes;
    private readonly IReadOnlyDictionary<string, IOtpDeliveryStrategy> _deliveryStrategies;
    private readonly IPasswordHasher<OtpCode> _hasher;
    private readonly OtpOptions _options;
    private readonly IMediator _mediator;

    /// <summary>
    /// Initializes a new instance of the <see cref="OtpService"/> class.
    /// </summary>
    public OtpService(
        AppDbContext context,
        ILoginModeService loginModes,
        IEnumerable<IOtpDeliveryStrategy> deliveryStrategies,
        IPasswordHasher<OtpCode> hasher,
        IOptions<OtpOptions> options,
        IMediator mediator)
    {
        _context = context;
        _loginModes = loginModes;
        _deliveryStrategies = deliveryStrategies.ToDictionary(
            strategy => strategy.Channel,
            StringComparer.OrdinalIgnoreCase);
        _hasher = hasher;
        _options = options.Value;
        _mediator = mediator;
    }

    #region Request OTP

    /// <inheritdoc />
    public async Task<Result<OtpResponseDto>> Request(RequestOtpDto request, CancellationToken cancellationToken = default)
    {
        try
        {
            var destination = request.Destination?.Trim().ToLowerInvariant();
            var channel = request.Channel?.Trim().ToUpperInvariant();
            var purpose = request.Purpose?.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(channel)
                || !_deliveryStrategies.TryGetValue(channel, out var strategy)
                || string.IsNullOrWhiteSpace(destination)
                || !strategy.IsDestinationValid(destination)
                || !ValidPurpose(purpose))
            {
                return Result<OtpResponseDto>.Failure("Invalid OTP request.");
            }

            var modeResult = await _loginModes.GetActiveMode(cancellationToken);
            if (modeResult.IsFailure || modeResult.Data is null)
            {
                return Result<OtpResponseDto>.Failure(modeResult.Message);
            }

            var mode = modeResult.Data;
            if (channel == OtpChannels.Email && mode.Code == LoginModeCodes.PhoneOnly && !mode.RequireEmailVerification)
            {
                return Result<OtpResponseDto>.Failure("Email OTP is not supported by the active login mode.");
            }

            var now = DateTime.UtcNow;
            var recent = await _context.OtpCodes
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(x => x.Destination == destination && x.Channel == channel && x.Purpose == purpose, cancellationToken);

            if (recent != null && recent.CreatedAt.AddSeconds(_options.ResendCooldownSeconds) > now)
            {
                return Result<OtpResponseDto>.Failure("Please wait before requesting another OTP.");
            }

            var user = await _context.Users.FirstOrDefaultAsync(x => x.Email == destination && x.IsDeleted == false, cancellationToken);
            if (purpose == OtpPurposes.VerifyEmail)
            {
                if (user != null && user.EmailVerifiedAt != null)
                {
                    return Result<OtpResponseDto>.Failure("A user with this email is already registered.");
                }
            }
            else if (purpose is OtpPurposes.Login or OtpPurposes.ResetPassword or OtpPurposes.ChangePassword && user == null)
            {
                return Result<OtpResponseDto>.Failure("Unable to send OTP.");
            }

            var unusedOtps = await _context.OtpCodes
                .Where(x => x.Destination == destination && x.Channel == channel && x.Purpose == purpose && !x.IsUsed && x.RevokedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var oldOtp in unusedOtps)
            {
                oldOtp.RevokedAt = now;
            }

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var expires = now.AddMinutes(_options.LifetimeMinutes);

            var otp = new OtpCode
            {
                Id = NewId(),
                UserId = user?.Id,
                Channel = channel,
                Purpose = purpose!,
                Destination = destination,
                ExpiresAt = expires,
                MaxAttemptCount = _options.MaxAttempts,
                CreatedAt = now
            };
            otp.CodeHash = _hasher.HashPassword(otp, code);

            await _context.OtpCodes.AddAsync(otp, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            try
            {
                await strategy.SendOtpAsync(destination, code, expires, purpose!, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                otp.RevokedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync(CancellationToken.None);
                return Result<OtpResponseDto>.Failure("Unable to send OTP.");
            }

            await _mediator.Publish(new CleanupExpiredOtpEvent(), cancellationToken);

            return Result<OtpResponseDto>.Success(new OtpResponseDto(expires, _options.ResendCooldownSeconds), "OTP has been sent.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<OtpResponseDto>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    #endregion

    #region Request Change Password OTP

    /// <inheritdoc />
    public async Task<Result<OtpResponseDto>> RequestChangePasswordOtp(int userId, CancellationToken cancellationToken = default)
    {
        try
        {
            var user = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId && u.IsDeleted == false, cancellationToken);

            if (user is null || string.IsNullOrWhiteSpace(user.Email))
            {
                return Result<OtpResponseDto>.Failure("User does not have an active registered email address.");
            }

            return await Request(new RequestOtpDto
            {
                Destination = user.Email,
                Channel = OtpChannels.Email,
                Purpose = OtpPurposes.ChangePassword
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<OtpResponseDto>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    #endregion

    #region Verify OTP

    /// <inheritdoc />
    public async Task<Result<long>> Verify(VerifyOtpDto request, CancellationToken cancellationToken = default)
    {
        try
        {
            var destination = request.Destination?.Trim().ToLowerInvariant();
            var channel = request.Channel?.Trim().ToUpperInvariant();
            var purpose = request.Purpose?.Trim().ToUpperInvariant();
            var code = request.Code?.Trim();

            if (string.IsNullOrWhiteSpace(destination)
                || string.IsNullOrWhiteSpace(channel)
                || string.IsNullOrWhiteSpace(purpose)
                || string.IsNullOrWhiteSpace(code)
                || code.Length < 6)
            {
                return Result<long>.Failure("Invalid or expired OTP.");
            }

            var now = DateTime.UtcNow;

            var otp = await _context.OtpCodes
                .Include(x => x.User)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(x => x.Destination == destination && x.Channel == channel && x.Purpose == purpose, cancellationToken);

            if (otp == null || otp.IsUsed || otp.RevokedAt != null || otp.ExpiresAt <= now || otp.FailedAttemptCount >= otp.MaxAttemptCount)
            {
                return Result<long>.Failure("Invalid or expired OTP.");
            }

            if (_hasher.VerifyHashedPassword(otp, otp.CodeHash, code) == PasswordVerificationResult.Failed)
            {
                otp.FailedAttemptCount++;
                if (otp.FailedAttemptCount >= otp.MaxAttemptCount)
                {
                    otp.RevokedAt = now;
                }

                await _context.SaveChangesAsync(cancellationToken);
                return Result<long>.Failure("Invalid or expired OTP.");
            }

            otp.IsUsed = true;
            otp.UsedAt = now;

            if (otp.User != null && purpose == OtpPurposes.VerifyEmail)
            {
                otp.User.EmailVerifiedAt = now;
            }

            if (otp.User != null && purpose == OtpPurposes.VerifyPhone)
            {
                otp.User.PhoneVerifiedAt = now;
            }

            await _context.SaveChangesAsync(cancellationToken);
            await _mediator.Publish(new CleanupExpiredOtpEvent(), cancellationToken);

            return Result<long>.Success(otp.Id, "OTP verified.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<long>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    #endregion

    #region Attach User

    /// <inheritdoc />
    public async Task<Result> AttachUserAsync(long otpId, int userId, CancellationToken cancellationToken = default)
    {
        try
        {
            var otp = await _context.OtpCodes.FirstOrDefaultAsync(x => x.Id == otpId, cancellationToken);
            if (otp is not null && otp.UserId is null)
            {
                otp.UserId = userId;
                await _context.SaveChangesAsync(cancellationToken);
            }

            return Result.Success();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }

    #endregion

    #region Helpers

    private static bool ValidPurpose(string? value)
    {
        return value is OtpPurposes.VerifyEmail or OtpPurposes.VerifyPhone or OtpPurposes.Login or OtpPurposes.ResetPassword or OtpPurposes.ChangePassword;
    }

    private static long NewId()
    {
        return (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() << 20) | (uint)RandomNumberGenerator.GetInt32(0, 1 << 20);
    }

    #endregion
}
