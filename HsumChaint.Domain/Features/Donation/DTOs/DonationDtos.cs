using System.Text.Json.Serialization;
using HsumChaint.Shared;
using HsumChaint.Shared.CommonEnum;

namespace HsumChaint.Domain.Features.Donation.DTOs
{
    public class CreateDonationRequestDto
    {
        public int MonasterySpaceId { get; set; }
        public DonationType DonationType { get; set; }
        public string? CustomDonationType { get; set; }
        public string? Note { get; set; }
        public decimal? Amount { get; set; }
        public decimal? Quantity { get; set; }
        public DateTime? PickupTime { get; set; }
        public DateTime? DropoffTime { get; set; }
    }

    public class CreateManualDonationRequestDto : CreateDonationRequestDto
    {
        public int? DonorId { get; set; }
        public string? DonorName { get; set; }
    }

    public class DonationDto
    {
        public int Id { get; set; }
        public int MonasterySpaceId { get; set; }
        public int? DonorId { get; set; }
        public string? DonorName { get; set; }
        public DonationType DonationType { get; set; }
        public string? CustomDonationType { get; set; }
        public string? Note { get; set; }
        public decimal? Amount { get; set; }
        public decimal? Quantity { get; set; }
        public DonationStatus Status { get; set; }
        public int? ReviewerId { get; set; }
        [JsonConverter(typeof(UtcNullableDateTimeJsonConverter))]
        public DateTime? CreatedAt { get; set; }
        [JsonConverter(typeof(UtcNullableDateTimeJsonConverter))]
        public DateTime? ReviewedAt { get; set; }
        [JsonConverter(typeof(UtcNullableDateTimeJsonConverter))]
        public DateTime? PickupTime { get; set; }
        [JsonConverter(typeof(UtcNullableDateTimeJsonConverter))]
        public DateTime? DropoffTime { get; set; }
        [JsonConverter(typeof(UtcNullableDateTimeJsonConverter))]
        public DateTime? CompletedAt { get; set; }
    }

    public class ReviewDonationRequestDto
    {
        public DonationStatus Status { get; set; }
        public string? Note { get; set; }
    }

    public class UpdateDonationStatusRequestDto
    {
        public DonationStatus Status { get; set; }
        public string? Note { get; set; }
    }

    public class DonationStatusDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = null!;
        public string Label { get; set; } = null!;
    }

    public class ScheduleDonationRequestDto
    {
        public DateTime? PickupTime { get; set; }
        public DateTime? DropoffTime { get; set; }
    }

    public class DonationQueryDto : PaginationRequest
    {
        public int? MonasterySpaceId { get; set; }
        public int? DonorId { get; set; }
        public DonationStatus? Status { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
    }

    public class DonationFeedQueryDto : CursorPaginationRequest
    {
        public int? MonasterySpaceId { get; set; }
        public int? DonorId { get; set; }
        public DonationStatus? Status { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
    }

    public class CreateBatchDonationRequestDto
    {
        public int MonasterySpaceId { get; set; }
        public List<CreateManualDonationRequestDto> Donations { get; set; } = new();
    }

    public class CreateRecurringDonationRequestDto
    {
        // Optional for backward compatibility; existing clients use UTC (zero).
        public int TimeZoneOffsetMinutes { get; set; }
        public int MonasterySpaceId { get; set; }
        public DonationType DonationType { get; set; }
        public string? CustomDonationType { get; set; }
        public string? Note { get; set; }
        public decimal? Amount { get; set; }
        public decimal? Quantity { get; set; }
        public DateTime StartDate { get; set; }
        public int DayOfMonth { get; set; }
        public int MonthsCount { get; set; }
        public TimeSpan? PickupTimeOfDay { get; set; }
        public TimeSpan? DropoffTimeOfDay { get; set; }
    }

    public class CreateManualRecurringDonationRequestDto : CreateRecurringDonationRequestDto
    {
        public int? DonorId { get; set; }
        public string? DonorName { get; set; }
    }

    public class MonthlyCalendarQueryDto
    {
        public int? MonasterySpaceId { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public DonationStatus? Status { get; set; }
    }

    /// <summary>Monthly donation calendar summary including completed totals and per-monastery breakdown.</summary>
    public class MonthlyDonationSummaryDto
    {
        /// <summary>Calendar year.</summary>
        public int Year { get; set; }
        /// <summary>Calendar month (1-12).</summary>
        public int Month { get; set; }
        /// <summary>Total number of donations in the month across all included statuses.</summary>
        public int TotalDonationsCount { get; set; }
        /// <summary>Total number of completed donations in the month.</summary>
        public int CompletedDonationsCount { get; set; }
        /// <summary>Total monetary amount summed from completed donations only.</summary>
        public decimal TotalAmount { get; set; }
        /// <summary>Completed donation totals grouped by monastery space.</summary>
        public List<MonasteryDonationBreakdownDto> MonasteryBreakdown { get; set; } = new();
        /// <summary>Daily grouped donations for the month.</summary>
        public List<DailyDonationSummaryDto> Days { get; set; } = new();
    }

    /// <summary>Completed donation summary for a single monastery space within a month.</summary>
    public class MonasteryDonationBreakdownDto
    {
        /// <summary>Monastery space identifier.</summary>
        public int MonasterySpaceId { get; set; }
        /// <summary>Display name of the monastery space.</summary>
        public string MonasteryName { get; set; } = string.Empty;
        /// <summary>Number of completed donations for this monastery space.</summary>
        public int CompletedDonationsCount { get; set; }
        /// <summary>Total completed donation amount for this monastery space.</summary>
        public decimal CompletedAmount { get; set; }
    }

    public class DailyDonationSummaryDto
    {
        public int Day { get; set; }
        public string Date { get; set; } = null!;
        public int DonationsCount { get; set; }
        public List<DonationDto> Donations { get; set; } = new();
    }
}
