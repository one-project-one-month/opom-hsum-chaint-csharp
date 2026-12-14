using System.Collections.Generic;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces;

public interface ILoginModeResolver
{
    Result<ILoginModeProvider> Resolve(string? code);

    IReadOnlyList<LoginModeDto> GetDefaultModes();

    LoginMode GetDefaultActiveMode();
}
