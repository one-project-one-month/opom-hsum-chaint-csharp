using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces
{
    public interface ILoginModeService
    {
        Task<Result<LoginMode>> GetActiveMode(CancellationToken cancellationToken = default);

        Task<Result<IReadOnlyList<LoginModeDto>>> GetAllModes(CancellationToken cancellationToken = default);

        Task<Result> UpdateActiveMode(int adminUserId, UpdateLoginModeRequestDto request, CancellationToken cancellationToken = default);
    }
}
