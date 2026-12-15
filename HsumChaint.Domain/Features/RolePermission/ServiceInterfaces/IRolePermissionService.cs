using HsumChaint.Shared;
using HsumChaint.Domain.Features.RolePermission.DTOs;

namespace HsumChaint.Domain.Features.RolePermission.ServiceInterfaces;

public interface IRolePermissionService
{
    Task<PagedResult<RoleDto>> GetRoles(PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
    Task<Result<RoleDto>> GetRole(int id, CancellationToken cancellationToken = default);
    Task<Result<RoleDto>> CreateRole(CreateRoleRequestDto request, CancellationToken cancellationToken = default);
    Task<Result<RoleDto>> UpdateRole(int id, UpdateRoleRequestDto request, CancellationToken cancellationToken = default);
    Task<Result<bool>> DeleteRole(int id, CancellationToken cancellationToken = default);
    Task<PagedResult<PermissionDto>> GetPermissions(PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
    Task<Result<bool>> AssignPermissions(AssignRolePermissionsRequestDto request, CancellationToken cancellationToken = default);
    Task<List<string>> GetUserPermissions(int userId, CancellationToken cancellationToken = default);

    Task<PagedResult<SpaceRoleDto>> GetSpaceRoles(PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
    Task<Result<SpaceRoleDto>> GetSpaceRole(int id, CancellationToken cancellationToken = default);
    Task<Result<SpaceRoleDto>> CreateSpaceRole(CreateSpaceRoleRequestDto request, CancellationToken cancellationToken = default);
    Task<Result<SpaceRoleDto>> UpdateSpaceRole(int id, UpdateSpaceRoleRequestDto request, CancellationToken cancellationToken = default);
    Task<Result<bool>> DeleteSpaceRole(int id, CancellationToken cancellationToken = default);
    Task<PagedResult<SpacePermissionDto>> GetSpacePermissions(PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
    Task<Result<bool>> AssignSpacePermissions(AssignSpaceRolePermissionsRequestDto request, CancellationToken cancellationToken = default);
}
