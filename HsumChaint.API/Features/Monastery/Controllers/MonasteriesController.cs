using HsumChaint.Shared;
using HsumChaint.API.Authorization;
using HsumChaint.Shared.Authorization;
using HsumChaint.API.Extensions;
using HsumChaint.Domain.Features.Monastery.DTOs;
using HsumChaint.Domain.Features.Monastery.ServiceInterfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HsumChaint.API.Features.Monastery.Controllers
{
    [Authorize]
    [Route("api/v1/monasteries")]
    [ApiController]
    public class MonasteriesController : ControllerBase
    {
        private readonly IMonasteryService _monasteryService;

        public MonasteriesController(IMonasteryService monasteryService)
        {
            _monasteryService = monasteryService;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> GetMonasteries([FromQuery] GetMonasteriesRequestDto request, CancellationToken cancellationToken)
        {
            var response = await _monasteryService.GetMonasteries(request ?? new GetMonasteriesRequestDto(), cancellationToken);
            return response.ToActionResult();
        }

        [AllowAnonymous]
        [HttpGet("feed")]
        public async Task<IActionResult> GetMonasteriesFeed([FromQuery] CursorPaginationRequest request, CancellationToken cancellationToken)
        {
            var response = await _monasteryService.GetMonasteriesFeed(request ?? new CursorPaginationRequest(), cancellationToken);
            return response.ToActionResult();
        }

        [AllowAnonymous]
        [HttpGet("search")]
        public async Task<IActionResult> SearchMonasteries([FromQuery] SearchMonasteriesRequestDto request, CancellationToken cancellationToken)
        {
            var response = await _monasteryService.SearchMonasteries(request ?? new SearchMonasteriesRequestDto(), cancellationToken);
            return response.ToActionResult();
        }

        [AllowAnonymous]
        [HttpGet("search/feed")]
        public async Task<IActionResult> SearchMonasteriesFeed([FromQuery] SearchMonasteriesFeedRequestDto request, CancellationToken cancellationToken)
        {
            var response = await _monasteryService.SearchMonasteriesFeed(request ?? new SearchMonasteriesFeedRequestDto(), cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost]
        [HasPermission(Permissions.Monastery.Create)]
        public async Task<IActionResult> Create(CreateMonasteryRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.CreateMonastery(currentUserId.Value, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("mine")]
        public async Task<IActionResult> GetMine([FromQuery] PaginationRequest pagination, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.GetMyMonasteries(currentUserId.Value, pagination, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("mine/feed")]
        public async Task<IActionResult> GetMineFeed([FromQuery] CursorPaginationRequest pagination, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.GetMyMonasteriesFeed(currentUserId.Value, pagination ?? new CursorPaginationRequest(), cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("{id}")]
        [HasPermission(SpacePermissions.SpaceView)]
        public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.GetMonastery(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPatch("{id}")]
        [HasPermission(SpacePermissions.SpaceUpdate)]
        public async Task<IActionResult> Update(int id, UpdateMonasteryRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.UpdateMonastery(currentUserId.Value, id, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpDelete("{id}")]
        [HasPermission(SpacePermissions.SpaceDelete)]
        public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.DeleteMonastery(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("{id}/invitations")]
        [HasPermission(SpacePermissions.SpaceInviteMember)]
        public async Task<IActionResult> InviteMember(int id, InviteMemberRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.InviteMember(currentUserId.Value, id, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("invitations/{invitationId}/respond")]
        [HasPermission(Permissions.Invitation.Respond)]
        public async Task<IActionResult> RespondToInvitation(int invitationId, RespondInvitationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.RespondToInvitation(currentUserId.Value, invitationId, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("{id}/members")]
        [HasPermission(SpacePermissions.SpaceViewMembers)]
        public async Task<IActionResult> GetMembers(int id, [FromQuery] PaginationRequest pagination, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.GetMembers(currentUserId.Value, id, pagination, cancellationToken);
            return response.ToActionResult();
        }

        /// <summary>
        /// Retrieves a cursor-paginated feed of members for a monastery space.
        /// </summary>
        [HttpGet("{id}/members/feed")]
        [HasPermission(SpacePermissions.SpaceViewMembers)]
        public async Task<IActionResult> GetMembersFeed(int id, [FromQuery] CursorPaginationRequest pagination, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.GetMembersFeed(currentUserId.Value, id, pagination ?? new CursorPaginationRequest(), cancellationToken);
            return response.ToActionResult();
        }

        [HttpPut("{id}/members/{memberUserId}/role")]
        [HasPermission(SpacePermissions.SpaceUpdateMemberRole)]
        public async Task<IActionResult> UpdateMemberRole(int id, int memberUserId, UpdateMemberRoleRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.UpdateMemberRole(currentUserId.Value, id, memberUserId, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpDelete("{id}/members/{memberUserId}")]
        [HasPermission(SpacePermissions.SpaceRemoveMember)]
        public async Task<IActionResult> RemoveMember(int id, int memberUserId, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.RemoveMember(currentUserId.Value, id, memberUserId, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("{id}/permissions")]
        public async Task<IActionResult> GetPermissions(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.GetSpacePermissions(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("{id}/roles")]
        public async Task<IActionResult> GetRoles(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _monasteryService.GetSpaceRoles(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }
    }
}
