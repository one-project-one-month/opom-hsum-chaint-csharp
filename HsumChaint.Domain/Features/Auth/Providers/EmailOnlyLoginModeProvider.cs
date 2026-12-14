using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.Providers;

public sealed class EmailOnlyLoginModeProvider : ILoginModeProvider
{
    public string Code => LoginModeCodes.EmailOnly;

    public string DisplayName => "Email only";

    public Result ValidateLoginIdentifier(bool isEmail) =>
        isEmail
            ? Result.Success()
            : Result.Failure("Phone login is not allowed in email-only mode.");

    public Result ValidateRequiredContact(string? phoneNumber, string? email) =>
        email is null
            ? Result.Failure("The active login mode requires a valid phone number or email address.")
            : Result.Success();

    public Result ValidateConfigurationUpdate(UpdateLoginModeRequestDto request) =>
        request.RequirePhoneVerification
            ? Result.Failure("Phone verification is not available yet.")
            : Result.Success();
}
