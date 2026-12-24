using HsumChaint.Shared;
using HsumChaint.Shared.Authorization;
using HsumChaint.Database.Models;
using HsumChaint.Domain.Features.Donation.DTOs;
using HsumChaint.Domain.Features.Donation.Events;
using HsumChaint.Domain.Features.Donation.ServiceInterfaces;
using HsumChaint.Shared.CommonEnum;
using MediatR;
using Microsoft.EntityFrameworkCore;
using DonationEntity = HsumChaint.Database.Models.DonorList;
using UserEntity = HsumChaint.Database.Models.User;

namespace HsumChaint.Domain.Features.Donation.Services
{
    public class DonationService : IDonationService
    {
        private readonly AppDbContext _dbContext;
        private readonly IPublisher _publisher;

        /// <summary>Initializes the donation service.</summary>
        public DonationService(AppDbContext dbContext, IPublisher publisher)
        {
            _dbContext = dbContext;
            _publisher = publisher;
        }

        public async Task<Result<DonationDto>> RequestDonation(int currentUserId, CreateDonationRequestDto request, CancellationToken cancellationToken = default)
        {
            var response = await ValidateDonationRequest(request, cancellationToken);
            if (response != null)
            {
                return response;
            }

            var donor = await _dbContext.Users.FirstOrDefaultAsync(x => x.Id == currentUserId && x.IsDeleted == false, cancellationToken);
            if (donor == null)
            {
                return Result<DonationDto>.Failure("Donor user not found.");
            }

            var donation = new DonationEntity
            {
                MonasterySpaceId = request.MonasterySpaceId,
                DonorId = currentUserId,
                DonorName = donor.Name,
                DonationType = request.DonationType.ToString(),
                DonationTypeValue = request.DonationType,
                CustomDonationType = request.CustomDonationType,
                Note = request.Note,
                Amount = request.Amount,
                Quantity = request.Quantity,
                Status = DonationStatus.PendingReview.ToString(),
                StatusValue = DonationStatus.PendingReview,
                CreatedAt = DateTime.UtcNow,
                PickupTime = request.PickupTime,
                DropoffTime = request.DropoffTime
            };

            await _dbContext.DonorLists.AddAsync(donation, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await _publisher.Publish(new DonationRequestedEvent(donation.Id, request.MonasterySpaceId, currentUserId, 1), cancellationToken);

            return Result<DonationDto>.Success(MapDonation(donation), "Donation request submitted successfully.");
        }

        public async Task<Result<DonationDto>> CreateManualDonation(int currentUserId, CreateManualDonationRequestDto request, CancellationToken cancellationToken = default)
        {
            var validation = await ValidateDonationRequest(request, cancellationToken);
            if (validation != null)
            {
                return validation;
            }

            var member = await GetMember(currentUserId, request.MonasterySpaceId, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanManageDonations(member, cancellationToken))
            {
                return Result<DonationDto>.Failure("User is not authorized to create manual donations for this monastery.");
            }

            var donor = request.DonorId.HasValue
                ? await _dbContext.Users.FirstOrDefaultAsync(x => x.Id == request.DonorId.Value && x.IsDeleted == false, cancellationToken)
                : null;

            if (request.DonorId.HasValue && donor == null)
            {
                return Result<DonationDto>.Failure("Donor user not found.");
            }

            request.DonorName = request.DonorName.NormalizeOptionalString();
            if (!request.DonorId.HasValue && request.DonorName == null)
            {
                return Result<DonationDto>.Failure("Donor name is required for manual donations without a donor account.");
            }

            var initialStatus = request.PickupTime.HasValue || request.DropoffTime.HasValue
                ? DonationStatus.Scheduled
                : DonationStatus.Accepted;

            var donation = new DonationEntity
            {
                MonasterySpaceId = request.MonasterySpaceId,
                DonorId = donor?.Id,
                DonorName = donor?.Name ?? request.DonorName,
                DonationType = request.DonationType.ToString(),
                DonationTypeValue = request.DonationType,
                CustomDonationType = request.CustomDonationType,
                Note = request.Note,
                Amount = request.Amount,
                Quantity = request.Quantity,
                Status = initialStatus.ToString(),
                StatusValue = initialStatus,
                ReviewerId = currentUserId,
                ReviewedAt = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
                PickupTime = request.PickupTime,
                DropoffTime = request.DropoffTime
            };

            await _dbContext.DonorLists.AddAsync(donation, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (donation.DonorId.HasValue)
            {
                await _publisher.Publish(new DonationRecordedEvent(donation.Id, request.MonasterySpaceId, donation.DonorId.Value, 1, currentUserId), cancellationToken);
            }

            return Result<DonationDto>.Success(MapDonation(donation), "Manual donation created successfully.");
        }

        public async Task<PagedResult<DonationDto>> GetDonations(int currentUserId, DonationQueryDto query, CancellationToken cancellationToken = default)
        {
            var pageNumber = query.PageNumber;
            var pageSize = query.PageSize;
            if (!pageNumber.TryGetPaginationOffset(pageSize, out var offset))
            {
                return PagedResult<DonationDto>.Failure("Page number and page size must be positive and within the supported range.");
            }
            if (!query.FromDate.IsValidDateRange(query.ToDate))
            {
                return PagedResult<DonationDto>.Failure("From date must be before or equal to to date.");
            }
            IQueryable<DonationEntity> donations = _dbContext.DonorLists.AsNoTracking();

            if (query.MonasterySpaceId.HasValue)
            {
                if (!await _dbContext.MonasterySpaces.AnyAsync(m => m.Id == query.MonasterySpaceId.Value && !m.IsDeleted, cancellationToken))
                    return PagedResult<DonationDto>.Failure("Monastery not found.");
                var member = await GetMember(currentUserId, query.MonasterySpaceId.Value, cancellationToken);
                if (member == null && !await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    return PagedResult<DonationDto>.Failure("User is not a member of this monastery.");
                }

                donations = donations.Where(x => x.MonasterySpaceId == query.MonasterySpaceId.Value);
            }
            else
            {
                if (!await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    if (await IsMonkUser(currentUserId, cancellationToken))
                    {
                        var memberSpaceIds = await GetMemberSpaceIds(currentUserId, cancellationToken);
                        donations = donations.Where(x =>
                            x.DonorId == currentUserId ||
                            (x.MonasterySpaceId.HasValue && memberSpaceIds.Contains(x.MonasterySpaceId.Value)));
                    }
                    else
                    {
                        donations = donations.Where(x => x.DonorId == currentUserId);
                    }
                }
            }

            if (query.DonorId.HasValue)
            {
                if (!query.MonasterySpaceId.HasValue && query.DonorId.Value != currentUserId && !await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    return PagedResult<DonationDto>.Failure("User is not authorized to view this donor history.");
                }

                donations = donations.Where(x => x.DonorId == query.DonorId.Value);
            }

            if (query.Status.HasValue)
            {
                donations = donations.Where(x => x.StatusValue == query.Status.Value);
            }

            if (query.FromDate.HasValue)
            {
                donations = donations.Where(x => x.CreatedAt >= query.FromDate.Value);
            }

            if (query.ToDate.HasValue)
            {
                donations = donations.Where(x => x.CreatedAt <= query.ToDate.Value);
            }

            var totalCount = await donations.CountAsync(cancellationToken);
            var donationEntities = await donations
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .Skip(offset)
                .Take(pageSize)
                .ToListAsync(cancellationToken);
            var list = donationEntities.Select(MapDonation).ToList();

            return PagedResult<DonationDto>.Success(list, new Pagination(pageNumber, pageSize, totalCount), "Donations retrieved successfully.");
        }

        public async Task<CursorPagedResult<DonationDto>> GetDonationsFeed(int currentUserId, DonationFeedQueryDto query, CancellationToken cancellationToken = default)
        {
            var pageSize = query.PageSize.IsPositive() ? query.PageSize : 15;
            if (!query.FromDate.IsValidDateRange(query.ToDate))
            {
                return CursorPagedResult<DonationDto>.Failure("From date must be before or equal to to date.");
            }
            IQueryable<DonationEntity> donations = _dbContext.DonorLists.AsNoTracking();

            if (query.MonasterySpaceId.HasValue)
            {
                if (!await _dbContext.MonasterySpaces.AnyAsync(m => m.Id == query.MonasterySpaceId.Value && !m.IsDeleted, cancellationToken))
                    return CursorPagedResult<DonationDto>.Failure("Monastery not found.");

                var member = await GetMember(currentUserId, query.MonasterySpaceId.Value, cancellationToken);
                if (member == null && !await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    return CursorPagedResult<DonationDto>.Failure("User is not a member of this monastery.");
                }

                donations = donations.Where(x => x.MonasterySpaceId == query.MonasterySpaceId.Value);
            }
            else
            {
                if (!await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    if (await IsMonkUser(currentUserId, cancellationToken))
                    {
                        var memberSpaceIds = await GetMemberSpaceIds(currentUserId, cancellationToken);
                        donations = donations.Where(x =>
                            x.DonorId == currentUserId ||
                            (x.MonasterySpaceId.HasValue && memberSpaceIds.Contains(x.MonasterySpaceId.Value)));
                    }
                    else
                    {
                        donations = donations.Where(x => x.DonorId == currentUserId);
                    }
                }
            }

            if (query.DonorId.HasValue)
            {
                if (!query.MonasterySpaceId.HasValue && query.DonorId.Value != currentUserId && !await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    return CursorPagedResult<DonationDto>.Failure("User is not authorized to view this donor history.");
                }

                donations = donations.Where(x => x.DonorId == query.DonorId.Value);
            }

            if (query.Status.HasValue)
            {
                donations = donations.Where(x => x.StatusValue == query.Status.Value);
            }

            if (query.FromDate.HasValue)
            {
                donations = donations.Where(x => x.CreatedAt >= query.FromDate.Value);
            }

            if (query.ToDate.HasValue)
            {
                donations = donations.Where(x => x.CreatedAt <= query.ToDate.Value);
            }

            if (query.LastId.HasValue && query.LastId.Value > 0)
            {
                donations = donations.Where(x => x.Id < query.LastId.Value);
            }

            var donationEntities = await donations
                .OrderByDescending(x => x.Id)
                .Take(pageSize + 1)
                .ToListAsync(cancellationToken);

            var hasNextPage = donationEntities.Count > pageSize;
            if (hasNextPage)
            {
                donationEntities.RemoveAt(pageSize);
            }

            var list = donationEntities.Select(MapDonation).ToList();
            var nextCursor = hasNextPage ? list.Last().Id : (int?)null;
            var pagination = new CursorPagination(nextCursor, hasNextPage, pageSize);

            return CursorPagedResult<DonationDto>.Success(list, pagination, "Donations feed retrieved successfully.");
        }

        public async Task<Result<DonationDto>> GetDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default)
        {
            var donation = await _dbContext.DonorLists.AsNoTracking().FirstOrDefaultAsync(x => x.Id == donationId, cancellationToken);
            if (donation == null)
            {
                return Result<DonationDto>.Failure("Donation not found.");
            }

            if (!await CanViewDonation(currentUserId, donation, cancellationToken))
            {
                return Result<DonationDto>.Failure("User is not authorized to view this donation.");
            }

            return Result<DonationDto>.Success(MapDonation(donation), "Donation retrieved successfully.");
        }

        public async Task<Result<DonationDto>> ReviewDonation(int currentUserId, int donationId, ReviewDonationRequestDto request, CancellationToken cancellationToken = default)
        {
            if (request.Status is not (DonationStatus.Accepted or DonationStatus.Rejected))
            {
                return Result<DonationDto>.Failure("Review status must be Accepted or Rejected.");
            }

            var donation = await _dbContext.DonorLists.FindAsync([donationId], cancellationToken);
            if (donation == null)
            {
                return Result<DonationDto>.Failure("Donation not found.");
            }

            var member = await GetMember(currentUserId, donation.MonasterySpaceId ?? 0, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanManageDonations(member, cancellationToken))
            {
                return Result<DonationDto>.Failure("User is not authorized to review this donation.");
            }

            if (donation.StatusValue is DonationStatus.Completed or DonationStatus.Cancelled)
            {
                return Result<DonationDto>.Failure("Completed or cancelled donations cannot be reviewed.");
            }

            donation.StatusValue = request.Status;
            donation.Status = request.Status.ToString();
            donation.ReviewerId = currentUserId;
            donation.ReviewedAt = DateTime.UtcNow;
            donation.Note = request.Note.NormalizeOptionalString() ?? donation.Note;
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _publisher.Publish(new DonationStatusChangedEvent(donation.Id, donation.MonasterySpaceId ?? 0, donation.DonorId, request.Status, currentUserId), cancellationToken);

            return Result<DonationDto>.Success(MapDonation(donation), "Donation reviewed successfully.");
        }

        public async Task<Result<DonationDto>> ScheduleDonation(int currentUserId, int donationId, ScheduleDonationRequestDto request, CancellationToken cancellationToken = default)
        {
            if (!request.PickupTime.HasValue && !request.DropoffTime.HasValue)
            {
                return Result<DonationDto>.Failure("Pickup time or dropoff time is required.");
            }

            var donation = await _dbContext.DonorLists.FindAsync([donationId], cancellationToken);
            if (donation == null)
            {
                return Result<DonationDto>.Failure("Donation not found.");
            }

            var member = await GetMember(currentUserId, donation.MonasterySpaceId ?? 0, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanScheduleDonations(member, cancellationToken))
            {
                return Result<DonationDto>.Failure("User is not authorized to schedule this donation.");
            }

            if (donation.StatusValue is DonationStatus.Rejected or DonationStatus.Cancelled or DonationStatus.Completed)
            {
                return Result<DonationDto>.Failure("Rejected, cancelled, or completed donations cannot be scheduled.");
            }

            donation.PickupTime = request.PickupTime;
            donation.DropoffTime = request.DropoffTime;
            donation.StatusValue = DonationStatus.Scheduled;
            donation.Status = DonationStatus.Scheduled.ToString();
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _publisher.Publish(new DonationStatusChangedEvent(donation.Id, donation.MonasterySpaceId ?? 0, donation.DonorId, DonationStatus.Scheduled, currentUserId), cancellationToken);

            return Result<DonationDto>.Success(MapDonation(donation), "Donation scheduled successfully.");
        }

        public async Task<Result<DonationDto>> CompleteDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default)
        {
            var donation = await _dbContext.DonorLists.FindAsync([donationId], cancellationToken);
            if (donation == null)
            {
                return Result<DonationDto>.Failure("Donation not found.");
            }

            var member = await GetMember(currentUserId, donation.MonasterySpaceId ?? 0, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanScheduleDonations(member, cancellationToken))
            {
                return Result<DonationDto>.Failure("User is not authorized to complete this donation.");
            }

            if (donation.StatusValue is DonationStatus.Rejected or DonationStatus.Cancelled)
            {
                return Result<DonationDto>.Failure("Rejected or cancelled donations cannot be completed.");
            }

            donation.StatusValue = DonationStatus.Completed;
            donation.Status = DonationStatus.Completed.ToString();
            donation.CompletedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _publisher.Publish(new DonationStatusChangedEvent(donation.Id, donation.MonasterySpaceId ?? 0, donation.DonorId, DonationStatus.Completed, currentUserId), cancellationToken);

            return Result<DonationDto>.Success(MapDonation(donation), "Donation completed successfully.");
        }

        public async Task<Result<DonationDto>> CancelDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default)
        {
            var donation = await _dbContext.DonorLists.FindAsync([donationId], cancellationToken);
            if (donation == null)
            {
                return Result<DonationDto>.Failure("Donation not found.");
            }

            var member = await GetMember(currentUserId, donation.MonasterySpaceId ?? 0, cancellationToken);
            if (donation.DonorId != currentUserId && !await IsSystemAdmin(currentUserId, cancellationToken) && !await CanManageDonations(member, cancellationToken))
            {
                return Result<DonationDto>.Failure("User is not authorized to cancel this donation.");
            }

            if (donation.StatusValue == DonationStatus.Completed)
            {
                return Result<DonationDto>.Failure("Completed donations cannot be cancelled.");
            }

            donation.StatusValue = DonationStatus.Cancelled;
            donation.Status = DonationStatus.Cancelled.ToString();
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _publisher.Publish(new DonationStatusChangedEvent(donation.Id, donation.MonasterySpaceId ?? 0, donation.DonorId, DonationStatus.Cancelled, currentUserId), cancellationToken);

            return Result<DonationDto>.Success(MapDonation(donation), "Donation cancelled successfully.");
        }

        public async Task<Result<List<DonationDto>>> CreateBatchManualDonations(int currentUserId, CreateBatchDonationRequestDto request, CancellationToken cancellationToken = default)
        {
            if (!request.MonasterySpaceId.IsPositive())
            {
                return Result<List<DonationDto>>.Failure("Monastery space id is required.");
            }

            if (request.Donations == null || request.Donations.Count == 0)
            {
                return Result<List<DonationDto>>.Failure("At least one donation must be provided.");
            }

            if (request.Donations.Count > 50)
            {
                return Result<List<DonationDto>>.Failure("Batch size cannot exceed 50 donations.");
            }

            var monasteryExists = await _dbContext.MonasterySpaces.AnyAsync(x => x.Id == request.MonasterySpaceId && !x.IsDeleted, cancellationToken);
            if (!monasteryExists)
            {
                return Result<List<DonationDto>>.Failure("Monastery not found.");
            }

            var member = await GetMember(currentUserId, request.MonasterySpaceId, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanManageDonations(member, cancellationToken))
            {
                return Result<List<DonationDto>>.Failure("User is not authorized to create donations for this monastery.");
            }

            // Pre-fetch all specified donors in a single query to eliminate N+1 DB round-trips
            var donorIds = request.Donations
                .Where(x => x.DonorId.HasValue)
                .Select(x => x.DonorId!.Value)
                .Distinct()
                .ToList();

            var donorsById = await _dbContext.Users
                .Where(x => donorIds.Contains(x.Id) && x.IsDeleted == false)
                .ToDictionaryAsync(x => x.Id, cancellationToken);

            var entities = new List<DonationEntity>();
            var now = DateTime.UtcNow;

            foreach (var item in request.Donations)
            {
                item.MonasterySpaceId = request.MonasterySpaceId;
                var fieldError = ValidateDonationFields(item);
                if (fieldError != null)
                {
                    return Result<List<DonationDto>>.Failure(fieldError);
                }

                UserEntity? donor = null;
                if (item.DonorId.HasValue)
                {
                    if (!donorsById.TryGetValue(item.DonorId.Value, out donor))
                    {
                        return Result<List<DonationDto>>.Failure($"Donor user with id {item.DonorId.Value} not found.");
                    }
                }

                item.DonorName = item.DonorName.NormalizeOptionalString();
                if (!item.DonorId.HasValue && item.DonorName == null)
                {
                    return Result<List<DonationDto>>.Failure("Donor name is required for manual donations without a donor account.");
                }

                var initialStatus = item.PickupTime.HasValue || item.DropoffTime.HasValue
                    ? DonationStatus.Scheduled
                    : DonationStatus.Accepted;

                var donation = new DonationEntity
                {
                    MonasterySpaceId = request.MonasterySpaceId,
                    DonorId = donor?.Id,
                    DonorName = donor?.Name ?? item.DonorName,
                    DonationType = item.DonationType.ToString(),
                    DonationTypeValue = item.DonationType,
                    CustomDonationType = item.CustomDonationType,
                    Note = item.Note,
                    Amount = item.Amount,
                    Quantity = item.Quantity,
                    Status = initialStatus.ToString(),
                    StatusValue = initialStatus,
                    ReviewerId = currentUserId,
                    ReviewedAt = now,
                    CreatedAt = now,
                    PickupTime = item.PickupTime,
                    DropoffTime = item.DropoffTime
                };

                entities.Add(donation);
            }

            await _dbContext.DonorLists.AddRangeAsync(entities, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            foreach (var donation in entities)
            {
                if (donation.DonorId.HasValue)
                {
                    await _publisher.Publish(new DonationRecordedEvent(donation.Id, request.MonasterySpaceId, donation.DonorId.Value, 1, currentUserId), cancellationToken);
                }
            }

            var resultList = entities.Select(MapDonation).ToList();
            return Result<List<DonationDto>>.Success(resultList, $"{resultList.Count} donations created successfully in batch.");
        }

        public async Task<Result<List<DonationDto>>> RequestRecurringDonation(int currentUserId, CreateRecurringDonationRequestDto request, CancellationToken cancellationToken = default)
        {
            var validation = await ValidateRecurringRequest(request, cancellationToken);
            if (validation != null)
            {
                return Result<List<DonationDto>>.Failure(validation);
            }

            var donor = await _dbContext.Users.FirstOrDefaultAsync(x => x.Id == currentUserId && x.IsDeleted == false, cancellationToken);
            if (donor == null)
            {
                return Result<List<DonationDto>>.Failure("Donor user not found.");
            }

            var seriesTag = Guid.NewGuid().ToString("N")[..8];
            var entities = new List<DonationEntity>();
            var now = DateTime.UtcNow;

            for (int i = 0; i < request.MonthsCount; i++)
            {
                var targetMonth = request.StartDate.AddMonths(i);
                var clampedDay = Math.Min(request.DayOfMonth, DateTime.DaysInMonth(targetMonth.Year, targetMonth.Month));
                var targetDate = new DateTime(targetMonth.Year, targetMonth.Month, clampedDay, 0, 0, 0, DateTimeKind.Utc);

                DateTime? pickup = request.PickupTimeOfDay.HasValue ? targetDate.Add(request.PickupTimeOfDay.Value).AddMinutes(-request.TimeZoneOffsetMinutes) : null;
                DateTime? dropoff = request.DropoffTimeOfDay.HasValue ? targetDate.Add(request.DropoffTimeOfDay.Value).AddMinutes(-request.TimeZoneOffsetMinutes) : null;

                var seriesNote = request.Note == null
                    ? $"[Series: {seriesTag}] ({i + 1}/{request.MonthsCount})"
                    : $"[Series: {seriesTag}] ({i + 1}/{request.MonthsCount}) - {request.Note}";

                var donation = new DonationEntity
                {
                    MonasterySpaceId = request.MonasterySpaceId,
                    DonorId = currentUserId,
                    DonorName = donor.Name,
                    DonationType = request.DonationType.ToString(),
                    DonationTypeValue = request.DonationType,
                    CustomDonationType = request.CustomDonationType,
                    Note = seriesNote,
                    Amount = request.Amount,
                    Quantity = request.Quantity,
                    Status = DonationStatus.PendingReview.ToString(),
                    StatusValue = DonationStatus.PendingReview,
                    CreatedAt = now,
                    PickupTime = pickup,
                    DropoffTime = dropoff
                };

                entities.Add(donation);
            }

            await _dbContext.DonorLists.AddRangeAsync(entities, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _publisher.Publish(new DonationRequestedEvent(entities[0].Id, request.MonasterySpaceId, currentUserId, request.MonthsCount), cancellationToken);

            var resultList = entities.Select(MapDonation).ToList();
            return Result<List<DonationDto>>.Success(resultList, $"Recurring donation series of {resultList.Count} donations requested successfully.");
        }

        public async Task<Result<List<DonationDto>>> CreateManualRecurringDonation(int currentUserId, CreateManualRecurringDonationRequestDto request, CancellationToken cancellationToken = default)
        {
            var validation = await ValidateRecurringRequest(request, cancellationToken);
            if (validation != null)
            {
                return Result<List<DonationDto>>.Failure(validation);
            }

            var member = await GetMember(currentUserId, request.MonasterySpaceId, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanManageDonations(member, cancellationToken))
            {
                return Result<List<DonationDto>>.Failure("User is not authorized to create manual donations for this monastery.");
            }

            var donor = request.DonorId.HasValue
                ? await _dbContext.Users.FirstOrDefaultAsync(x => x.Id == request.DonorId.Value && x.IsDeleted == false, cancellationToken)
                : null;

            if (request.DonorId.HasValue && donor == null)
            {
                return Result<List<DonationDto>>.Failure("Donor user not found.");
            }

            request.DonorName = request.DonorName.NormalizeOptionalString();
            if (!request.DonorId.HasValue && request.DonorName == null)
            {
                return Result<List<DonationDto>>.Failure("Donor name is required for manual donations without a donor account.");
            }

            var seriesTag = Guid.NewGuid().ToString("N")[..8];
            var entities = new List<DonationEntity>();
            var now = DateTime.UtcNow;

            for (int i = 0; i < request.MonthsCount; i++)
            {
                var targetMonth = request.StartDate.AddMonths(i);
                var clampedDay = Math.Min(request.DayOfMonth, DateTime.DaysInMonth(targetMonth.Year, targetMonth.Month));
                var targetDate = new DateTime(targetMonth.Year, targetMonth.Month, clampedDay, 0, 0, 0, DateTimeKind.Utc);

                DateTime? pickup = request.PickupTimeOfDay.HasValue ? targetDate.Add(request.PickupTimeOfDay.Value).AddMinutes(-request.TimeZoneOffsetMinutes) : null;
                DateTime? dropoff = request.DropoffTimeOfDay.HasValue ? targetDate.Add(request.DropoffTimeOfDay.Value).AddMinutes(-request.TimeZoneOffsetMinutes) : null;

                var initialStatus = pickup.HasValue || dropoff.HasValue ? DonationStatus.Scheduled : DonationStatus.Accepted;

                var seriesNote = request.Note == null
                    ? $"[Series: {seriesTag}] ({i + 1}/{request.MonthsCount})"
                    : $"[Series: {seriesTag}] ({i + 1}/{request.MonthsCount}) - {request.Note}";

                var donation = new DonationEntity
                {
                    MonasterySpaceId = request.MonasterySpaceId,
                    DonorId = donor?.Id,
                    DonorName = donor?.Name ?? request.DonorName,
                    DonationType = request.DonationType.ToString(),
                    DonationTypeValue = request.DonationType,
                    CustomDonationType = request.CustomDonationType,
                    Note = seriesNote,
                    Amount = request.Amount,
                    Quantity = request.Quantity,
                    Status = initialStatus.ToString(),
                    StatusValue = initialStatus,
                    ReviewerId = currentUserId,
                    ReviewedAt = now,
                    CreatedAt = now,
                    PickupTime = pickup,
                    DropoffTime = dropoff
                };

                entities.Add(donation);
            }

            await _dbContext.DonorLists.AddRangeAsync(entities, cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (donor is not null)
            {
                await _publisher.Publish(new DonationRecordedEvent(entities[0].Id, request.MonasterySpaceId, donor.Id, request.MonthsCount, currentUserId), cancellationToken);
            }

            var resultList = entities.Select(MapDonation).ToList();
            return Result<List<DonationDto>>.Success(resultList, $"Recurring donation series of {resultList.Count} donations created successfully.");
        }

        public async Task<Result<bool>> DeleteDonation(int currentUserId, int donationId, CancellationToken cancellationToken = default)
        {
            var donation = await _dbContext.DonorLists.FindAsync([donationId], cancellationToken);
            if (donation == null)
            {
                return Result<bool>.Failure("Donation not found.");
            }

            var member = await GetMember(currentUserId, donation.MonasterySpaceId ?? 0, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanManageDonations(member, cancellationToken))
            {
                return Result<bool>.Failure("User is not authorized to delete donations in this monastery.");
            }

            if (donation.StatusValue == DonationStatus.Completed)
            {
                return Result<bool>.Failure("Completed donations cannot be deleted.");
            }

            _dbContext.DonorLists.Remove(donation);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Result<bool>.Success(true, "Donation deleted successfully.");
        }

        public async Task<Result<MonthlyDonationSummaryDto>> GetMonthlyCalendar(int currentUserId, MonthlyCalendarQueryDto query, CancellationToken cancellationToken = default)
        {
            if (!query.Year.IsInInclusiveRange(2000, 2100))
            {
                return Result<MonthlyDonationSummaryDto>.Failure("Invalid year.");
            }

            if (!query.Month.IsInInclusiveRange(1, 12))
            {
                return Result<MonthlyDonationSummaryDto>.Failure("Invalid month.");
            }

            var myanmarOffset = TimeSpan.FromHours(6.5);
            var startOfMonthMyanmar = new DateTime(query.Year, query.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
            var startOfMonth = new DateTimeOffset(startOfMonthMyanmar, myanmarOffset).UtcDateTime;
            var startOfNextMonth = new DateTimeOffset(startOfMonthMyanmar.AddMonths(1), myanmarOffset).UtcDateTime;

            var donationsQuery = _dbContext.DonorLists.AsNoTracking();

            if (query.MonasterySpaceId.HasValue)
            {
                if (!await _dbContext.MonasterySpaces.AnyAsync(m => m.Id == query.MonasterySpaceId.Value && !m.IsDeleted, cancellationToken))
                    return Result<MonthlyDonationSummaryDto>.Failure("Monastery not found.");
                var member = await GetMember(currentUserId, query.MonasterySpaceId.Value, cancellationToken);
                if (member == null && !await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    return Result<MonthlyDonationSummaryDto>.Failure("User is not a member of this monastery.");
                }
                donationsQuery = donationsQuery.Where(x => x.MonasterySpaceId == query.MonasterySpaceId.Value);
            }
            else
            {
                if (!await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    if (await IsMonkUser(currentUserId, cancellationToken))
                    {
                        var memberSpaceIds = await GetMemberSpaceIds(currentUserId, cancellationToken);
                        donationsQuery = donationsQuery.Where(x =>
                            x.MonasterySpaceId.HasValue && memberSpaceIds.Contains(x.MonasterySpaceId.Value));
                    }
                    else
                    {
                        donationsQuery = donationsQuery.Where(x => x.DonorId == currentUserId);
                    }
                }
            }

            if (query.Status.HasValue)
            {
                donationsQuery = donationsQuery.Where(x => x.StatusValue == query.Status.Value);
            }

            donationsQuery = donationsQuery.Where(x =>
                (x.PickupTime != null && x.PickupTime >= startOfMonth && x.PickupTime < startOfNextMonth) ||
                (x.PickupTime == null && x.CreatedAt >= startOfMonth && x.CreatedAt < startOfNextMonth)
            );

            var donations = await donationsQuery
                .OrderBy(x => x.PickupTime ?? x.CreatedAt)
                .ToListAsync(cancellationToken);

            var completedDonations = donations
                .Where(x => x.StatusValue == DonationStatus.Completed)
                .ToList();

            var completedSpaceIds = completedDonations
                .Where(x => x.MonasterySpaceId.HasValue)
                .Select(x => x.MonasterySpaceId!.Value)
                .Distinct()
                .ToList();

            var monasteryNames = completedSpaceIds.Count == 0
                ? new Dictionary<int, string>()
                : await _dbContext.MonasterySpaces
                    .AsNoTracking()
                    .Where(m => completedSpaceIds.Contains(m.Id))
                    .ToDictionaryAsync(m => m.Id, m => m.MonasteryName ?? string.Empty, cancellationToken);

            var monasteryBreakdown = completedDonations
                .Where(x => x.MonasterySpaceId.HasValue)
                .GroupBy(x => x.MonasterySpaceId!.Value)
                .Select(g => new MonasteryDonationBreakdownDto
                {
                    MonasterySpaceId = g.Key,
                    MonasteryName = monasteryNames.TryGetValue(g.Key, out var name) && !string.IsNullOrWhiteSpace(name)
                        ? name
                        : $"Monastery {g.Key}",
                    CompletedDonationsCount = g.Count(),
                    CompletedAmount = g.Sum(x => x.Amount ?? 0)
                })
                .OrderByDescending(x => x.CompletedAmount)
                .ThenByDescending(x => x.CompletedDonationsCount)
                .ThenBy(x => x.MonasteryName, StringComparer.Ordinal)
                .ToList();

            var summary = new MonthlyDonationSummaryDto
            {
                Year = query.Year,
                Month = query.Month,
                TotalDonationsCount = donations.Count,
                CompletedDonationsCount = completedDonations.Count,
                TotalAmount = completedDonations.Sum(x => x.Amount ?? 0),
                MonasteryBreakdown = monasteryBreakdown
            };

            var groupedByDay = donations
                .GroupBy(x => DateTime.SpecifyKind((x.PickupTime ?? x.CreatedAt ?? startOfMonth).Add(myanmarOffset), DateTimeKind.Unspecified).Date)
                .OrderBy(g => g.Key);

            foreach (var group in groupedByDay)
            {
                summary.Days.Add(new DailyDonationSummaryDto
                {
                    Day = group.Key.Day,
                    Date = group.Key.ToString("yyyy-MM-dd"),
                    DonationsCount = group.Count(),
                    Donations = group.Select(MapDonation).ToList()
                });
            }

            return Result<MonthlyDonationSummaryDto>.Success(summary, "Monthly calendar summary retrieved successfully.");
        }

        /// <summary>Gets the nearest upcoming active donation for the current user or specified monastery space.</summary>
        public async Task<Result<DonationDto?>> GetUpcomingDonation(int currentUserId, int? monasterySpaceId = null, CancellationToken cancellationToken = default)
        {
            var donationsQuery = _dbContext.DonorLists.AsNoTracking();

            if (monasterySpaceId.HasValue)
            {
                if (!await _dbContext.MonasterySpaces.AnyAsync(m => m.Id == monasterySpaceId.Value && !m.IsDeleted, cancellationToken))
                {
                    return Result<DonationDto?>.Failure("Monastery not found.");
                }
                var member = await GetMember(currentUserId, monasterySpaceId.Value, cancellationToken);
                if (member == null && !await IsSystemAdmin(currentUserId, cancellationToken))
                {
                    return Result<DonationDto?>.Failure("User is not a member of this monastery.");
                }
                donationsQuery = donationsQuery.Where(x => x.MonasterySpaceId == monasterySpaceId.Value);
            }
            else if (!await IsSystemAdmin(currentUserId, cancellationToken))
            {
                if (await IsMonkUser(currentUserId, cancellationToken))
                {
                    var memberSpaceIds = await GetMemberSpaceIds(currentUserId, cancellationToken);
                    donationsQuery = donationsQuery.Where(x =>
                        x.MonasterySpaceId.HasValue && memberSpaceIds.Contains(x.MonasterySpaceId.Value));
                }
                else
                {
                    donationsQuery = donationsQuery.Where(x => x.DonorId == currentUserId);
                }
            }

            var now = DateTime.UtcNow;
            var activeStatuses = new[]
            {
                DonationStatus.PendingReview,
                DonationStatus.Accepted,
                DonationStatus.Scheduled
            };

            var upcoming = await donationsQuery
                .Where(x => activeStatuses.Contains(x.StatusValue))
                .Where(x =>
                    (x.PickupTime != null && x.PickupTime >= now) ||
                    (x.PickupTime == null && x.DropoffTime != null && x.DropoffTime >= now))
                .OrderBy(x => x.PickupTime ?? x.DropoffTime)
                .FirstOrDefaultAsync(cancellationToken);

            return Result<DonationDto?>.Success(
                upcoming is null ? null : MapDonation(upcoming),
                upcoming is null ? "No upcoming donation found." : "Upcoming donation retrieved successfully.");
        }

        public Task<Result<List<DonationStatusDto>>> GetDonationStatuses(CancellationToken cancellationToken = default)
        {
            var list = new List<DonationStatusDto>
            {
                new() { Id = (int)DonationStatus.PendingReview, Name = nameof(DonationStatus.PendingReview), Label = "လျှောက်ထားဆဲ" },
                new() { Id = (int)DonationStatus.Accepted, Name = nameof(DonationStatus.Accepted), Label = "လျှောက်ထားပြီး" },
                new() { Id = (int)DonationStatus.Scheduled, Name = nameof(DonationStatus.Scheduled), Label = "အချိန်သတ်မှတ်ပြီး" },
                new() { Id = (int)DonationStatus.Completed, Name = nameof(DonationStatus.Completed), Label = "လှူဒါန်းမှုပြီးစီး" },
                new() { Id = (int)DonationStatus.Rejected, Name = nameof(DonationStatus.Rejected), Label = "အလှူလက်မခံပါ" },
                new() { Id = (int)DonationStatus.Cancelled, Name = nameof(DonationStatus.Cancelled), Label = "ရုပ်သိမ်းပြီး" }
            };

            return Task.FromResult(Result<List<DonationStatusDto>>.Success(list, "Donation statuses retrieved successfully."));
        }

        public async Task<Result<DonationDto>> UpdateDonationStatus(int currentUserId, int donationId, UpdateDonationStatusRequestDto request, CancellationToken cancellationToken = default)
        {
            if (!request.Status.IsDefinedEnum())
            {
                return Result<DonationDto>.Failure("Invalid donation status.");
            }

            var donation = await _dbContext.DonorLists.FindAsync([donationId], cancellationToken);
            if (donation == null)
            {
                return Result<DonationDto>.Failure("Donation not found.");
            }

            var member = await GetMember(currentUserId, donation.MonasterySpaceId ?? 0, cancellationToken);
            if (!await IsSystemAdmin(currentUserId, cancellationToken) && !await CanManageDonations(member, cancellationToken) && !await CanScheduleDonations(member, cancellationToken))
            {
                return Result<DonationDto>.Failure("User is not authorized to update status of this donation.");
            }

            if (donation.StatusValue == DonationStatus.Completed && request.Status != DonationStatus.Completed)
            {
                return Result<DonationDto>.Failure("Completed donations cannot be changed to another status.");
            }

            donation.StatusValue = request.Status;
            donation.Status = request.Status.ToString();

            if (request.Status == DonationStatus.Completed)
            {
                donation.CompletedAt = DateTime.UtcNow;
            }
            else if (request.Status is DonationStatus.Accepted or DonationStatus.Rejected)
            {
                donation.ReviewerId = currentUserId;
                donation.ReviewedAt = DateTime.UtcNow;
            }

            var normalizedNote = request.Note.NormalizeOptionalString();
            if (normalizedNote != null)
            {
                donation.Note = normalizedNote;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _publisher.Publish(new DonationStatusChangedEvent(donation.Id, donation.MonasterySpaceId ?? 0, donation.DonorId, request.Status, currentUserId), cancellationToken);

            return Result<DonationDto>.Success(MapDonation(donation), "Donation status updated successfully.");
        }

        private async Task<string?> ValidateRecurringRequest(CreateRecurringDonationRequestDto request, CancellationToken cancellationToken)
        {
            if (!request.StartDate.Year.IsInInclusiveRange(2000, 2100))
                return "Start date must be between 2000 and 2100.";

            if (request.PickupTimeOfDay < TimeSpan.Zero || request.PickupTimeOfDay >= TimeSpan.FromDays(1)
                || request.DropoffTimeOfDay < TimeSpan.Zero || request.DropoffTimeOfDay >= TimeSpan.FromDays(1))
                return "Pickup and dropoff times must be within a calendar day.";

            if (!request.MonasterySpaceId.IsPositive())
                return "Monastery space id is required.";

            var monasteryExists = await _dbContext.MonasterySpaces.AnyAsync(x => x.Id == request.MonasterySpaceId && !x.IsDeleted, cancellationToken);
            if (!monasteryExists)
                return "Monastery not found.";

            if (!request.DayOfMonth.IsInInclusiveRange(1, 31))
                return "Day of month must be between 1 and 31.";

            if (!request.TimeZoneOffsetMinutes.IsInInclusiveRange(-840, 840))
                return "Invalid time zone offset.";

            if (!request.Amount.IsNullOrNonNegative() || !request.Quantity.IsNullOrNonNegative())
                return "Donation amount and quantity cannot be negative.";

            if (!request.DonationType.IsDefinedEnum())
                return "Invalid donation type.";

            if (!request.MonthsCount.IsInInclusiveRange(1, 24))
                return "Months count must be between 1 and 24.";

            request.CustomDonationType = request.CustomDonationType.NormalizeOptionalString();
            request.Note = request.Note.NormalizeOptionalString();
            if (request.DonationType == DonationType.Other && request.CustomDonationType == null)
                return "Custom donation type is required when donation type is Other.";

            return null;
        }

        private static string? ValidateDonationFields(CreateDonationRequestDto request)
        {
            request.CustomDonationType = request.CustomDonationType.NormalizeOptionalString();
            request.Note = request.Note.NormalizeOptionalString();

            if (!request.DonationType.IsDefinedEnum())
            {
                return "Invalid donation type.";
            }

            if (request.DonationType == DonationType.Other && request.CustomDonationType == null)
            {
                return "Custom donation type is required when donation type is Other.";
            }

            if (!request.Amount.IsNullOrNonNegative())
            {
                return "Donation amount cannot be negative.";
            }

            if (!request.Quantity.IsNullOrNonNegative())
            {
                return "Donation quantity cannot be negative.";
            }

            return null;
        }

        private async Task<Result<DonationDto>?> ValidateDonationRequest(CreateDonationRequestDto request, CancellationToken cancellationToken)
        {
            if (!request.MonasterySpaceId.IsPositive())
            {
                return Result<DonationDto>.Failure("Monastery space id is required.");
            }

            var monasteryExists = await _dbContext.MonasterySpaces.AnyAsync(x => x.Id == request.MonasterySpaceId && !x.IsDeleted, cancellationToken);
            if (!monasteryExists)
            {
                return Result<DonationDto>.Failure("Monastery not found.");
            }

            var fieldError = ValidateDonationFields(request);
            if (fieldError != null)
            {
                return Result<DonationDto>.Failure(fieldError);
            }

            return null;
        }

        private Task<bool> IsSystemAdmin(int userId, CancellationToken cancellationToken) => _dbContext.Users.AnyAsync(u => u.Id == userId && u.IsDeleted == false && u.Role != null && !u.Role.IsDeleted && u.Role.Name == SystemRoles.Admin, cancellationToken);

        private Task<bool> IsMonkUser(int userId, CancellationToken cancellationToken) => _dbContext.Users.AnyAsync(u => u.Id == userId && u.IsDeleted == false && u.Role != null && !u.Role.IsDeleted && u.Role.Name == SystemRoles.Monk, cancellationToken);

        private async Task<bool> CanViewDonation(int currentUserId, DonationEntity donation, CancellationToken cancellationToken)
        {
            if (donation.DonorId == currentUserId || await IsSystemAdmin(currentUserId, cancellationToken))
            {
                return true;
            }

            return await GetMember(currentUserId, donation.MonasterySpaceId ?? 0, cancellationToken) != null;
        }

        private async Task<List<int>> GetMemberSpaceIds(int userId, CancellationToken cancellationToken) =>
            await _dbContext.MonasteryMembers
                .AsNoTracking()
                .Where(m => m.UserId == userId && m.MonasterySpaceId.HasValue)
                .Select(m => m.MonasterySpaceId!.Value)
                .ToListAsync(cancellationToken);

        private async Task<MonasteryMember?> GetMember(int userId, int monasterySpaceId, CancellationToken cancellationToken)
        {
            return await _dbContext.MonasteryMembers
                .FirstOrDefaultAsync(x => x.UserId == userId && x.MonasterySpaceId == monasterySpaceId, cancellationToken);
        }

        private async Task<bool> CanManageDonations(MonasteryMember? member, CancellationToken cancellationToken)
        {
            return member is not null && (member.IsOwner == true || await HasRolePermission(member.SpaceRoleId, SpacePermissions.DonationReview, cancellationToken));
        }

        private async Task<bool> CanScheduleDonations(MonasteryMember? member, CancellationToken cancellationToken)
        {
            return member is not null && (member.IsOwner == true || await HasRolePermission(member.SpaceRoleId, SpacePermissions.DonationSchedule, cancellationToken));
        }

        private Task<bool> HasRolePermission(int spaceRoleId, string permission, CancellationToken cancellationToken) => _dbContext.SpaceRolePermissions.AnyAsync(rp =>
            rp.SpaceRoleId == spaceRoleId && !rp.IsDeleted && !rp.SpaceRole.IsDeleted && !rp.SpacePermission.IsDeleted && rp.SpacePermission.Name == permission, cancellationToken);

        private static DonationDto MapDonation(DonationEntity donation)
        {
            return new DonationDto
            {
                Id = donation.Id,
                MonasterySpaceId = donation.MonasterySpaceId ?? 0,
                DonorId = donation.DonorId,
                DonorName = donation.DonorName,
                DonationType = donation.DonationTypeValue,
                CustomDonationType = donation.CustomDonationType,
                Note = donation.Note,
                Amount = donation.Amount,
                Quantity = donation.Quantity,
                Status = donation.StatusValue,
                ReviewerId = donation.ReviewerId,
                CreatedAt = donation.CreatedAt,
                ReviewedAt = donation.ReviewedAt,
                PickupTime = donation.PickupTime,
                DropoffTime = donation.DropoffTime,
                CompletedAt = donation.CompletedAt
            };
        }

    }
}
