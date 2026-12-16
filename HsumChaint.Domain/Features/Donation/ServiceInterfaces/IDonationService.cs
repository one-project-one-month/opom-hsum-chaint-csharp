using HsumChaint.Shared;
using HsumChaint.Domain.Features.Donation.DTOs;

namespace HsumChaint.Domain.Features.Donation.ServiceInterfaces
{
    public interface IDonationService
    {
        Task<Result<DonationDto>> RequestDonation(int currentUserId, CreateDonationRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<DonationDto>> CreateManualDonation(int currentUserId, CreateManualDonationRequestDto request, CancellationToken cancellationToken = default);
        Task<PagedResult<DonationDto>> GetDonations(int currentUserId, DonationQueryDto query, CancellationToken cancellationToken = default);
        Task<CursorPagedResult<DonationDto>> GetDonationsFeed(int currentUserId, DonationFeedQueryDto query, CancellationToken cancellationToken = default);
        Task<Result<DonationDto>> GetDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default);
        Task<Result<DonationDto>> ReviewDonation(int currentUserId, int donationId, ReviewDonationRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<DonationDto>> ScheduleDonation(int currentUserId, int donationId, ScheduleDonationRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<DonationDto>> CompleteDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default);
        Task<Result<DonationDto>> CancelDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default);
        Task<Result<List<DonationDto>>> CreateBatchManualDonations(int currentUserId, CreateBatchDonationRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<List<DonationDto>>> RequestRecurringDonation(int currentUserId, CreateRecurringDonationRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<List<DonationDto>>> CreateManualRecurringDonation(int currentUserId, CreateManualRecurringDonationRequestDto request, CancellationToken cancellationToken = default);
        Task<Result<bool>> DeleteDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default);
        Task<Result<MonthlyDonationSummaryDto>> GetMonthlyCalendar(int currentUserId, MonthlyCalendarQueryDto query, CancellationToken cancellationToken = default);
        /// <summary>Gets the nearest upcoming active donation for the current user or specified monastery space.</summary>
        Task<Result<DonationDto?>> GetUpcomingDonation(int currentUserId, int? monasterySpaceId = null, CancellationToken cancellationToken = default);
        Task<Result<List<DonationStatusDto>>> GetDonationStatuses(CancellationToken cancellationToken = default);
        Task<Result<DonationDto>> UpdateDonationStatus(int currentUserId, int donationId, UpdateDonationStatusRequestDto request, CancellationToken cancellationToken = default);
    }
}
