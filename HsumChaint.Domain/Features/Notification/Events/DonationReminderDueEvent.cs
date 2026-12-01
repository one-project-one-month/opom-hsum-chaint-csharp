using MediatR;

namespace HsumChaint.Domain.Features.Notification.Events;

/// <summary>Published periodically to trigger due pickup and dropoff donation reminders.</summary>
public sealed record DonationReminderDueEvent(DateTime WindowStartUtc, DateTime WindowEndUtc) : INotification;
