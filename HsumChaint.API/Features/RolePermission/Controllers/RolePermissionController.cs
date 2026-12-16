using HsumChaint.API.Extensions;
using HsumChaint.Shared;
using HsumChaint.API.Authorization;
using HsumChaint.Domain.Features.RolePermission.DTOs;
using HsumChaint.Domain.Features.RolePermission.ServiceInterfaces;
using HsumChaint.Shared.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HsumChaint.API.Features.RolePermission.Controllers;

[ApiController]
[Route("api/v1/roles")]
public class RolePermissionController(IRolePermissionService service) : ControllerBase
{
    [HttpGet, HasPermission(Permissions.Roles.View)]
    public async Task<IActionResult> GetRoles([FromQuery] PaginationRequest pagination, CancellationToken cancellationToken) => (await service.GetRoles(pagination, cancellationToken)).ToActionResult();

    [HttpGet("{id:int}"), HasPermission(Permissions.Roles.View)]
    public async Task<IActionResult> GetRole(int id, CancellationToken cancellationToken) => (await service.GetRole(id, cancellationToken)).ToActionResult();

    [HttpPost, HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> CreateRole(CreateRoleRequestDto request, CancellationToken cancellationToken) => (await service.CreateRole(request, cancellationToken)).ToActionResult();

    [HttpPut("{id:int}"), HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> UpdateRole(int id, UpdateRoleRequestDto request, CancellationToken cancellationToken) =>
        (await service.UpdateRole(id, request, cancellationToken)).ToActionResult();

    [HttpDelete("{id:int}"), HasPermission(Permissions.Roles.Manage)]
    public async Task<IActionResult> DeleteRole(int id, CancellationToken cancellationToken) => (await service.DeleteRole(id, cancellationToken)).ToActionResult();

    [HttpGet("/api/v1/permissions"), HasPermission(Permissions.Roles.View)]
    public async Task<IActionResult> GetPermissions([FromQuery] PaginationRequest pagination, CancellationToken cancellationToken) => (await service.GetPermissions(pagination, cancellationToken)).ToActionResult();

    [HttpPost("assign-permissions"), HasPermission(Permissions.Roles.Assign)]
    public async Task<IActionResult> AssignPermissions(AssignRolePermissionsRequestDto request, CancellationToken cancellationToken) => (await service.AssignPermissions(request, cancellationToken)).ToActionResult();
}
