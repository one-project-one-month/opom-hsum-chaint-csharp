using HsumChaint.API.Authorization;
using HsumChaint.Shared.Authorization;
using HsumChaint.API.Extensions;
using HsumChaint.Domain.Features.Donation.DTOs;
using HsumChaint.Domain.Features.Donation.ServiceInterfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HsumChaint.API.Features.Donation.Controllers
{
    [Authorize]
    [Route("api/v1/donations")]
    [ApiController]
    public class DonationsController : ControllerBase
    {
        private readonly IDonationService _donationService;

        public DonationsController(IDonationService donationService)
        {
            _donationService = donationService;
        }

        [HttpPost("request")]
        [HasPermission(Permissions.Donation.Create)]
        public async Task<IActionResult> RequestDonation(CreateDonationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.RequestDonation(currentUserId.Value, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("manual")]
        [HasPermission(Permissions.Donation.Create)]
        public async Task<IActionResult> CreateManualDonation(CreateManualDonationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.CreateManualDonation(currentUserId.Value, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet]
        [HasPermission(Permissions.Donation.View)]
        public async Task<IActionResult> GetDonations([FromQuery] DonationQueryDto query, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.GetDonations(currentUserId.Value, query, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("feed")]
        [HasPermission(Permissions.Donation.View)]
        public async Task<IActionResult> GetDonationsFeed([FromQuery] DonationFeedQueryDto query, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.GetDonationsFeed(currentUserId.Value, query, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("{id}")]
        [HasPermission(Permissions.Donation.View)]
        public async Task<IActionResult> GetDonation(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.GetDonation(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("{id}/review")]
        [HasPermission(Permissions.Donation.Review)]
        public async Task<IActionResult> ReviewDonation(int id, ReviewDonationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.ReviewDonation(currentUserId.Value, id, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPut("{id}/schedule")]
        [HasPermission(Permissions.Donation.Schedule)]
        public async Task<IActionResult> ScheduleDonation(int id, ScheduleDonationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.ScheduleDonation(currentUserId.Value, id, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("{id}/complete")]
        [HasPermission(Permissions.Donation.Schedule)]
        public async Task<IActionResult> CompleteDonation(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.CompleteDonation(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("{id}/cancel")]
        [HasPermission(Permissions.Donation.Cancel)]
        public async Task<IActionResult> CancelDonation(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.CancelDonation(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("batch")]
        [HasPermission(Permissions.Donation.Create)]
        public async Task<IActionResult> CreateBatchDonations(CreateBatchDonationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.CreateBatchManualDonations(currentUserId.Value, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("recurring/request")]
        [HasPermission(Permissions.Donation.Create)]
        public async Task<IActionResult> RequestRecurringDonation(CreateRecurringDonationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.RequestRecurringDonation(currentUserId.Value, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpPost("recurring/manual")]
        [HasPermission(Permissions.Donation.Create)]
        public async Task<IActionResult> CreateManualRecurringDonation(CreateManualRecurringDonationRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.CreateManualRecurringDonation(currentUserId.Value, request, cancellationToken);
            return response.ToActionResult();
        }

        [HttpDelete("{id}")]
        [HasPermission(Permissions.Donation.Delete)]
        public async Task<IActionResult> DeleteDonation(int id, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.DeleteDonation(currentUserId.Value, id, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("calendar")]
        [HasPermission(Permissions.Donation.View)]
        public async Task<IActionResult> GetMonthlyCalendar([FromQuery] MonthlyCalendarQueryDto query, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.GetMonthlyCalendar(currentUserId.Value, query, cancellationToken);
            return response.ToActionResult();
        }

        /// <summary>Gets the nearest upcoming active donation for the authenticated user or specified monastery space.</summary>
        [HttpGet("upcoming")]
        [HasPermission(Permissions.Donation.View)]
        public async Task<IActionResult> GetUpcomingDonation([FromQuery] int? monasterySpaceId, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.GetUpcomingDonation(currentUserId.Value, monasterySpaceId, cancellationToken);
            return response.ToActionResult();
        }

        [HttpGet("statuses")]
        [AllowAnonymous]
        public async Task<IActionResult> GetStatuses(CancellationToken cancellationToken)
        {
            var response = await _donationService.GetDonationStatuses(cancellationToken);
            return response.ToActionResult();
        }

        [HttpPut("{id}/status")]
        [HasPermission(Permissions.Donation.Review)]
        public async Task<IActionResult> UpdateDonationStatus(int id, UpdateDonationStatusRequestDto request, CancellationToken cancellationToken)
        {
            var currentUserId = User.GetCurrentUserId();
            if (!currentUserId.HasValue)
            {
                return Unauthorized();
            }

            var response = await _donationService.UpdateDonationStatus(currentUserId.Value, id, request, cancellationToken);
            return response.ToActionResult();
        }
    }
}
