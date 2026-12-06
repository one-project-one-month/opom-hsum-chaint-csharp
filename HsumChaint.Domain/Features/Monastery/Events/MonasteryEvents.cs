using MediatR;

namespace HsumChaint.Domain.Features.Monastery.Events;

/// <summary>Published when a user is invited to join a monastery space.</summary>
public sealed record InvitationSentEvent(int InvitationId, int MonasterySpaceId, int InvitedUserId, int InvitedById, int SpaceRoleId) : INotification;

/// <summary>Published when an invited user accepts or declines a monastery invitation.</summary>
public sealed record InvitationRespondedEvent(int InvitationId, int MonasterySpaceId, int InvitedUserId, int InvitedById, bool Accepted) : INotification;

/// <summary>Published when a monastery member's space role is updated.</summary>
public sealed record MemberRoleChangedEvent(int MonasterySpaceId, int MemberUserId, int SpaceRoleId, int ChangedByUserId) : INotification;

/// <summary>Published when a member is removed from a monastery space.</summary>
public sealed record MemberRemovedEvent(int MonasterySpaceId, int MemberUserId, int RemovedByUserId) : INotification;

/// <summary>Published when a monastery space is soft-deleted.</summary>
public sealed record MonasteryDeletedEvent(int MonasterySpaceId, int DeletedByUserId) : INotification;
