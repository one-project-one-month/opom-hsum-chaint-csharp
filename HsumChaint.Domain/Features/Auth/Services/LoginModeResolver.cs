using System;
using System.Collections.Generic;
using System.Linq;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.Providers;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.Services;

public sealed class LoginModeResolver : ILoginModeResolver
{
    private readonly IReadOnlyList<ILoginModeProvider> _orderedProviders;
    private readonly IReadOnlyDictionary<string, ILoginModeProvider> _providersByCode;

    public LoginModeResolver(IEnumerable<ILoginModeProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);

        var providerList = providers.ToList();
        var map = new Dictionary<string, ILoginModeProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in providerList)
        {
            map[provider.Code] = provider;
        }

        _orderedProviders = providerList;
        _providersByCode = map;
    }

    public static LoginModeResolver CreateDefault() =>
        new([
            new PhoneOnlyLoginModeProvider(),
            new EmailOnlyLoginModeProvider(),
            new PhoneOrEmailLoginModeProvider()
        ]);

    public Result<ILoginModeProvider> Resolve(string? code)
    {
        var normalizedCode = code?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedCode))
        {
            return Result<ILoginModeProvider>.Failure("Login mode code is required.");
        }

        if (!_providersByCode.TryGetValue(normalizedCode, out var provider))
        {
            return Result<ILoginModeProvider>.Failure("Invalid login mode code.");
        }

        return Result<ILoginModeProvider>.Success(provider);
    }

    public IReadOnlyList<LoginModeDto> GetDefaultModes()
    {
        return _orderedProviders
            .Select(provider => new LoginModeDto(
                provider.Code,
                provider.DisplayName,
                string.Equals(provider.Code, LoginModeCodes.EmailOnly, StringComparison.OrdinalIgnoreCase),
                false,
                false))
            .ToList();
    }

    public LoginMode GetDefaultActiveMode()
    {
        var defaultProvider = _providersByCode.TryGetValue(LoginModeCodes.EmailOnly, out var emailOnly)
            ? emailOnly
            : _orderedProviders.FirstOrDefault();

        return new LoginMode
        {
            Id = 2,
            Code = defaultProvider?.Code ?? LoginModeCodes.EmailOnly,
            DisplayName = defaultProvider?.DisplayName ?? "Email only",
            IsActive = true
        };
    }
}
