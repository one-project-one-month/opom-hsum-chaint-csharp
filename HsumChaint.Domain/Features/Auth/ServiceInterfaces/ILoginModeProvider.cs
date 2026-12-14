using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces;

public interface ILoginModeProvider
{
    string Code { get; }

    string DisplayName { get; }

    Result ValidateLoginIdentifier(bool isEmail);

    Result ValidateRequiredContact(string? phoneNumber, string? email);

    Result ValidateConfigurationUpdate(UpdateLoginModeRequestDto request);
}
