using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;
using HsumChaint.Shared;
using Microsoft.EntityFrameworkCore;

namespace HsumChaint.Domain.Features.Auth.Services;

public class LoginModeService : ILoginModeService
{
    private readonly AppDbContext _context;
    private readonly ILoginModeResolver _loginModeResolver;

    public LoginModeService(AppDbContext context)
        : this(context, LoginModeResolver.CreateDefault())
    {
    }

    public LoginModeService(AppDbContext context, ILoginModeResolver loginModeResolver)
    {
        _context = context;
        _loginModeResolver = loginModeResolver;
    }

    #region GetActiveMode
    public async Task<Result<LoginMode>> GetActiveMode(CancellationToken cancellationToken = default)
    {
        try
        {
            var mode = await _context.LoginModes.FirstOrDefaultAsync(x => x.IsActive, cancellationToken);
            if (mode != null)
            {
                return Result<LoginMode>.Success(mode);
            }

            return Result<LoginMode>.Success(_loginModeResolver.GetDefaultActiveMode());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<LoginMode>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region GetAllModes
    public async Task<Result<IReadOnlyList<LoginModeDto>>> GetAllModes(CancellationToken cancellationToken = default)
    {
        try
        {
            var modes = await _context.LoginModes
                .OrderBy(x => x.Id)
                .Select(x => new LoginModeDto
                {
                    Code = x.Code,
                    DisplayName = x.DisplayName,
                    IsActive = x.IsActive,
                    RequirePhoneVerification = x.RequirePhoneVerification,
                    RequireEmailVerification = x.RequireEmailVerification
                })
                .ToListAsync(cancellationToken);

            IReadOnlyList<LoginModeDto> result = modes.Count == 0
                ? _loginModeResolver.GetDefaultModes()
                : modes;

            return Result<IReadOnlyList<LoginModeDto>>.Success(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result<IReadOnlyList<LoginModeDto>>.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion

    #region UpdateActiveMode
    public async Task<Result> UpdateActiveMode(int adminUserId, UpdateLoginModeRequestDto request, CancellationToken cancellationToken = default)
    {
        try
        {
            var providerResult = _loginModeResolver.Resolve(request.Code);
            if (providerResult.IsFailure || providerResult.Data is null)
            {
                return Result.Failure(providerResult.Message);
            }

            var configValidation = providerResult.Data.ValidateConfigurationUpdate(request);
            if (configValidation.IsFailure)
            {
                return configValidation;
            }

            var modes = await _context.LoginModes.ToListAsync(cancellationToken);
            var selected = modes.FirstOrDefault(x => string.Equals(x.Code, providerResult.Data.Code, StringComparison.OrdinalIgnoreCase));
            if (selected == null)
            {
                return Result.Failure("Invalid login mode code.");
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            foreach (var mode in modes)
            {
                mode.IsActive = false;
            }

            selected.IsActive = true;
            selected.RequirePhoneVerification = false;
            selected.RequireEmailVerification = request.RequireEmailVerification;
            selected.UpdatedById = adminUserId;
            selected.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success("Login mode updated.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Result.Failure($"Application layer err: {ex.Message} {ex.InnerException}");
        }
    }
    #endregion
}
