using HsumChaint.Shared.CommonEnum;
using MediatR;

namespace HsumChaint.Domain.Features.Donation.Events;

/// <summary>Published when a donor submits a single or recurring donation request.</summary>
public sealed record DonationRequestedEvent(int DonationId, int MonasterySpaceId, int DonorId, int MonthsCount) : INotification;

/// <summary>Published when a monastery records a manual donation for a registered donor.</summary>
public sealed record DonationRecordedEvent(int DonationId, int MonasterySpaceId, int DonorId, int MonthsCount, int RecordedByUserId) : INotification;

/// <summary>Published when a donation's status changes.</summary>
public sealed record DonationStatusChangedEvent(int DonationId, int MonasterySpaceId, int? DonorId, DonationStatus Status, int ChangedByUserId) : INotification;
