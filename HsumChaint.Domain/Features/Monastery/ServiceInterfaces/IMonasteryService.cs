using HsumChaint.Shared;
using HsumChaint.Domain.Features.Monastery.DTOs;
using HsumChaint.Domain.Features.RolePermission.DTOs;

namespace HsumChaint.Domain.Features.Monastery.ServiceInterfaces
{
    public interface IMonasteryService
    {
        Task<PagedResult<MonasterySpaceDto>> GetMonasteries(GetMonasteriesRequestDto request, CancellationToken cancellationToken = default);
        Task<PagedResult<MonasterySpaceDto>> SearchMonasteries(SearchMonasteriesRequestDto request, CancellationToken cancellationToken = default);
        Task<CursorPagedResult<MonasterySpaceDto>> GetMonasteriesFeed(CursorPaginationRequest request, CancellationToken cancellationToken = default);
        Task<CursorPagedResult<MonasterySpaceDto>> SearchMonasteriesFeed(SearchMonasteriesFeedRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<MonasterySpaceDto>> CreateMonastery(int currentUserId, CreateMonasteryRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<MonasterySpaceDto>> UpdateMonastery(int currentUserId, int monasterySpaceId, UpdateMonasteryRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<bool>> DeleteMonastery(int currentUserId, int monasterySpaceId, CancellationToken cancellationToken = default);
        Task<Result<MonasterySpaceDto>> GetMonastery(int currentUserId, int monasterySpaceId, CancellationToken cancellationToken = default);
        Task<PagedResult<MonasterySpaceDto>> GetMyMonasteries(int currentUserId, PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        Task<CursorPagedResult<MonasterySpaceDto>> GetMyMonasteriesFeed(int currentUserId, CursorPaginationRequest request, CancellationToken cancellationToken = default);
        Task<Result<InvitationResponseDto>> InviteMember(int currentUserId, int monasterySpaceId, InviteMemberRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<InvitationResponseDto>> RespondToInvitation(int currentUserId, int invitationId, RespondInvitationRequestDto request, CancellationToken cancellationToken = default);
        Task<PagedResult<MonasteryMemberDto>> GetMembers(int currentUserId, int monasterySpaceId, PaginationRequest? pagination = null, CancellationToken cancellationToken = default);
        /// <summary>
        /// Retrieves a cursor-paginated feed of members belonging to a monastery space.
        /// </summary>
        Task<CursorPagedResult<MonasteryMemberDto>> GetMembersFeed(int currentUserId, int monasterySpaceId, CursorPaginationRequest request, CancellationToken cancellationToken = default);
        Task<Result<MonasteryMemberDto>> UpdateMemberRole(int currentUserId, int monasterySpaceId, int memberUserId, UpdateMemberRoleRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<MonasteryMemberDto>> RemoveMember(int currentUserId, int monasterySpaceId, int memberUserId, CancellationToken cancellationToken = default);
        Task<Result<List<SpacePermissionDto>>> GetSpacePermissions(int currentUserId, int monasterySpaceId, CancellationToken cancellationToken = default);
        Task<Result<List<SpaceRoleDto>>> GetSpaceRoles(int currentUserId, int monasterySpaceId, CancellationToken cancellationToken = default);
    }
}
