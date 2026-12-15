using HsumChaint.API.Authorization;
using HsumChaint.API.Extensions;
using HsumChaint.Domain.Features.RolePermission.DTOs;
using HsumChaint.Domain.Features.RolePermission.ServiceInterfaces;
using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HsumChaint.API.Features.RolePermission.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/space-roles")]
public class SpaceRolesController(IRolePermissionService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetSpaceRoles([FromQuery] PaginationRequest pagination, CancellationToken cancellationToken) =>
        (await service.GetSpaceRoles(pagination, cancellationToken)).ToActionResult();

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetSpaceRole(int id, CancellationToken cancellationToken) =>
        (await service.GetSpaceRole(id, cancellationToken)).ToActionResult();

    [HttpPost, HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> CreateSpaceRole(CreateSpaceRoleRequestDto request, CancellationToken cancellationToken) =>
        (await service.CreateSpaceRole(request, cancellationToken)).ToActionResult();

    [HttpPut("{id:int}"), HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> UpdateSpaceRole(int id, UpdateSpaceRoleRequestDto request, CancellationToken cancellationToken) =>
        (await service.UpdateSpaceRole(id, request, cancellationToken)).ToActionResult();

    [HttpDelete("{id:int}"), HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> DeleteSpaceRole(int id, CancellationToken cancellationToken) =>
        (await service.DeleteSpaceRole(id, cancellationToken)).ToActionResult();

    [HttpPost("assign-permissions"), HasPermission(Permissions.Roles.Assign)]
    public async Task<IActionResult> AssignSpacePermissions(AssignSpaceRolePermissionsRequestDto request, CancellationToken cancellationToken) =>
        (await service.AssignSpacePermissions(request, cancellationToken)).ToActionResult();

    [HttpGet("/api/v1/space-permissions")]
    public async Task<IActionResult> GetSpacePermissions([FromQuery] PaginationRequest pagination, CancellationToken cancellationToken) =>
        (await service.GetSpacePermissions(pagination, cancellationToken)).ToActionResult();
}
