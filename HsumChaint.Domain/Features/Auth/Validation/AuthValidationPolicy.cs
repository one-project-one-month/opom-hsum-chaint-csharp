using System.Text.RegularExpressions;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Domain.Features.Auth.Services;
using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;

namespace HsumChaint.Domain.Features.Auth.Validation;

/// <summary>
/// Encapsulates input normalization and validation rules for authentication requests.
/// </summary>
public sealed class AuthValidationPolicy
{
    private const string PhoneDigitsPattern = @"^\+?[0-9]+$";
    private const string AsciiPasswordPattern = @"^[\x21-\x7E]+$";
    private readonly ILoginModeResolver _loginModeResolver;

    public AuthValidationPolicy()
        : this(LoginModeResolver.CreateDefault())
    {
    }

    public AuthValidationPolicy(ILoginModeResolver loginModeResolver)
    {
        _loginModeResolver = loginModeResolver;
    }

    /// <summary>
    /// Normalizes and validates a Monk registration request against the active login mode.
    /// </summary>
    public Result ValidateMonkRegister(RegisterMonkRequestDto request, LoginModeDto activeMode)
    {
        if (!request.Name.TryNormalizeRequiredString(out var normalizedName)
            || !request.Password.TryNormalizeRequiredString(out _))
        {
            return Result.Failure("Name and password are required.");
        }

        if (!request.MonasteryName.TryNormalizeRequiredString(out var normalizedMonasteryName))
        {
            return Result.Failure("Monastery Name is required.");
        }

        if (!request.MonasteryAddress.TryNormalizeRequiredString(out var normalizedMonasteryAddress))
        {
            return Result.Failure("Monastery Address is required.");
        }

        request.Name = normalizedName;
        request.MonasteryName = normalizedMonasteryName;
        request.MonasteryAddress = normalizedMonasteryAddress;
        request.PhoneNumber = request.PhoneNumber.NormalizeOptionalString();
        request.Email = request.Email.NormalizeOptionalString()?.ToLowerInvariant();
        request.ContactPhoneNumber = request.ContactPhoneNumber.NormalizeOptionalString();
        request.Otp = request.Otp.NormalizeOptionalString() ?? string.Empty;

        return ValidateCommonRegisterFields(
            request.PhoneNumber,
            request.Email,
            request.ContactPhoneNumber,
            request.Password,
            activeMode);
    }

    /// <summary>
    /// Normalizes and validates a Donor registration request against the active login mode.
    /// </summary>
    public Result ValidateDonorRegister(RegisterDonorRequestDto request, LoginModeDto activeMode)
    {
        if (!request.Name.TryNormalizeRequiredString(out var normalizedName)
            || !request.Password.TryNormalizeRequiredString(out _))
        {
            return Result.Failure("Name and password are required.");
        }

        request.Name = normalizedName;
        request.PhoneNumber = request.PhoneNumber.NormalizeOptionalString();
        request.Email = request.Email.NormalizeOptionalString()?.ToLowerInvariant();
        request.ContactPhoneNumber = request.ContactPhoneNumber.NormalizeOptionalString();
        request.Otp = request.Otp.NormalizeOptionalString() ?? string.Empty;

        return ValidateCommonRegisterFields(
            request.PhoneNumber,
            request.Email,
            request.ContactPhoneNumber,
            request.Password,
            activeMode);
    }

    /// <summary>
    /// Normalizes and validates an administrator user-creation request against the active login mode.
    /// </summary>
    public Result ValidateAdminCreateUser(AdminCreateUserRequestDto request, LoginModeDto activeMode)
    {
        if (!request.Name.TryNormalizeRequiredString(out var normalizedName)
            || !request.Password.TryNormalizeRequiredString(out _))
        {
            return Result.Failure("Name and password are required.");
        }

        if (request.RoleId == SystemRoles.MonkId)
        {
            if (!request.MonasteryName.TryNormalizeRequiredString(out var normalizedMonasteryName))
            {
                return Result.Failure("Monastery Name is required.");
            }

            if (!request.MonasteryAddress.TryNormalizeRequiredString(out var normalizedMonasteryAddress))
            {
                return Result.Failure("Monastery Address is required.");
            }

            request.MonasteryName = normalizedMonasteryName;
            request.MonasteryAddress = normalizedMonasteryAddress;
        }
        else
        {
            request.MonasteryName = request.MonasteryName.NormalizeOptionalString();
            request.MonasteryAddress = request.MonasteryAddress.NormalizeOptionalString();
        }

        request.Name = normalizedName;
        request.PhoneNumber = request.PhoneNumber.NormalizeOptionalString();
        request.Email = request.Email.NormalizeOptionalString()?.ToLowerInvariant();
        request.ContactPhoneNumber = request.ContactPhoneNumber.NormalizeOptionalString();

        return ValidateCommonRegisterFields(
            request.PhoneNumber,
            request.Email,
            request.ContactPhoneNumber,
            request.Password,
            activeMode);
    }

    /// <summary>
    /// Normalizes and validates a login request against the active login mode.
    /// </summary>
    public Result ValidateLogin(
        LoginRequestDto request,
        LoginModeDto activeMode,
        out string normalizedIdentifier,
        out bool isEmail,
        out bool legacyPhoneNumberProvided)
    {
        normalizedIdentifier = string.Empty;
        isEmail = false;

        var hasIdentifier = !string.IsNullOrWhiteSpace(request.Identifier);
        legacyPhoneNumberProvided = !hasIdentifier && !string.IsNullOrWhiteSpace(request.PhoneNumber);
        var rawIdentifier = hasIdentifier ? request.Identifier : (request.PhoneNumber ?? request.Email);

        if (!rawIdentifier.TryNormalizeRequiredString(out var trimmedIdentifier)
            || !request.Password.TryNormalizeRequiredString(out _))
        {
            return Result.Failure(GetInvalidCredentialsMessage(rawIdentifier, legacyPhoneNumberProvided));
        }

        normalizedIdentifier = trimmedIdentifier.ToLowerInvariant();
        isEmail = normalizedIdentifier.Contains('@');

        var providerResult = _loginModeResolver.Resolve(activeMode.Code);
        if (providerResult.IsFailure || providerResult.Data is null)
        {
            return Result.Failure(providerResult.Message);
        }

        if (providerResult.Data.ValidateLoginIdentifier(isEmail).IsFailure)
        {
            return Result.Failure(GetInvalidCredentialsMessage(normalizedIdentifier, legacyPhoneNumberProvided));
        }

        if ((!isEmail && !Regex.IsMatch(normalizedIdentifier, PhoneDigitsPattern))
            || !Regex.IsMatch(request.Password, AsciiPasswordPattern))
        {
            return Result.Failure(GetInvalidCredentialsMessage(normalizedIdentifier, legacyPhoneNumberProvided));
        }

        return Result.Success();
    }

    /// <summary>
    /// Normalizes and validates a reset-password request.
    /// </summary>
    public Result ValidateResetPassword(
        ResetPasswordRequestDto request,
        out string normalizedEmail,
        out string normalizedOtp,
        out string normalizedPassword)
    {
        normalizedEmail = request.Email.NormalizeOptionalString()?.ToLowerInvariant() ?? string.Empty;
        normalizedOtp = request.Otp.NormalizeOptionalString() ?? string.Empty;
        normalizedPassword = string.Empty;

        if (string.IsNullOrWhiteSpace(normalizedEmail) || !normalizedEmail.IsValidEmail())
        {
            return Result.Failure("A valid email address is required.");
        }

        if (string.IsNullOrWhiteSpace(normalizedOtp) || normalizedOtp.Length < 6)
        {
            return Result.Failure("Invalid or expired OTP.");
        }

        if (!request.NewPassword.TryNormalizeRequiredString(out normalizedPassword)
            || normalizedPassword.Length < 6
            || !Regex.IsMatch(normalizedPassword, AsciiPasswordPattern))
        {
            return Result.Failure("Password must be at least 6 characters and contain English characters and symbols only.");
        }

        return Result.Success();
    }

    /// <summary>
    /// Normalizes and validates a change-password request.
    /// </summary>
    public Result ValidateChangePassword(
        ChangePasswordRequestDto request,
        out string normalizedOtp,
        out string normalizedNewPassword)
    {
        normalizedOtp = request.Otp.NormalizeOptionalString() ?? string.Empty;
        normalizedNewPassword = string.Empty;

        if (string.IsNullOrWhiteSpace(request.CurrentPassword))
        {
            return Result.Failure("Current password is required.");
        }

        if (string.IsNullOrWhiteSpace(normalizedOtp) || normalizedOtp.Length < 6)
        {
            return Result.Failure("Invalid or expired OTP.");
        }

        if (!request.NewPassword.TryNormalizeRequiredString(out normalizedNewPassword)
            || normalizedNewPassword.Length < 6
            || !Regex.IsMatch(normalizedNewPassword, AsciiPasswordPattern))
        {
            return Result.Failure("New password must be at least 6 characters and contain English characters and symbols only.");
        }

        if (request.CurrentPassword == normalizedNewPassword)
        {
            return Result.Failure("New password cannot be the same as the current password.");
        }

        return Result.Success();
    }

    /// <summary>
    /// Builds the appropriate invalid-credentials error message based on the identifier type.
    /// </summary>
    public static string GetInvalidCredentialsMessage(string? identifier, bool legacyPhoneNumberProvided)
    {
        var isEmail = identifier?.Contains('@') ?? false;
        if (isEmail && !legacyPhoneNumberProvided)
        {
            return "Invalid identifier or password.";
        }

        return "Phone number or password incorrect!";
    }

    private Result ValidateCommonRegisterFields(
        string? phoneNumber,
        string? email,
        string? contactPhoneNumber,
        string password,
        LoginModeDto activeMode)
    {
        var providerResult = _loginModeResolver.Resolve(activeMode.Code);
        if (providerResult.IsFailure || providerResult.Data is null)
        {
            return Result.Failure(providerResult.Message);
        }

        var contactResult = providerResult.Data.ValidateRequiredContact(phoneNumber, email);
        if (contactResult.IsFailure)
        {
            return contactResult;
        }

        if (!email.IsValidEmail())
        {
            return Result.Failure("Email address is invalid.");
        }

        if (phoneNumber is not null && !Regex.IsMatch(phoneNumber, PhoneDigitsPattern))
        {
            return Result.Failure("Phone number must contain English digits only.");
        }

        if (contactPhoneNumber is not null && !Regex.IsMatch(contactPhoneNumber, PhoneDigitsPattern))
        {
            return Result.Failure("Contact phone number must contain English digits only.");
        }

        if (!Regex.IsMatch(password, AsciiPasswordPattern))
        {
            return Result.Failure("Password must contain English characters and symbols only.");
        }

        return Result.Success();
    }
}
