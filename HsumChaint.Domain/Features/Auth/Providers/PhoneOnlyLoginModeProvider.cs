using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.Providers;

public sealed class PhoneOnlyLoginModeProvider : ILoginModeProvider
{
    public string Code => LoginModeCodes.PhoneOnly;

    public string DisplayName => "Phone only";

    public Result ValidateLoginIdentifier(bool isEmail) =>
        isEmail
            ? Result.Failure("Email login is not allowed in phone-only mode.")
            : Result.Success();

    public Result ValidateRequiredContact(string? phoneNumber, string? email) =>
        phoneNumber is null
            ? Result.Failure("The active login mode requires a valid phone number or email address.")
            : Result.Success();

    public Result ValidateConfigurationUpdate(UpdateLoginModeRequestDto request) =>
        request.RequirePhoneVerification
            ? Result.Failure("Phone verification is not available yet.")
            : Result.Success();
}
