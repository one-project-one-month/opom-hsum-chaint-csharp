using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.Providers;

public sealed class PhoneOrEmailLoginModeProvider : ILoginModeProvider
{
    public string Code => LoginModeCodes.PhoneOrEmail;

    public string DisplayName => "Phone or email";

    public Result ValidateLoginIdentifier(bool isEmail) => Result.Success();

    public Result ValidateRequiredContact(string? phoneNumber, string? email) =>
        phoneNumber is null && email is null
            ? Result.Failure("The active login mode requires a valid phone number or email address.")
            : Result.Success();

    public Result ValidateConfigurationUpdate(UpdateLoginModeRequestDto request) =>
        request.RequirePhoneVerification
            ? Result.Failure("Phone verification is not available yet.")
            : Result.Success();
}
