using HsumChaint.Domain.Features.Notification.Events;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HsumChaint.Domain.Features.Notification;

/// <summary>Periodically publishes donation reminder events every minute.</summary>
public sealed class DonationReminderWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DonationReminderWorker> _logger;

    /// <summary>Initializes the reminder background worker.</summary>
    public DonationReminderWorker(IServiceScopeFactory scopeFactory, ILogger<DonationReminderWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        var lastTickUtc = DateTime.UtcNow;

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var nowUtc = DateTime.UtcNow;

                try
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var publisher = scope.ServiceProvider.GetRequiredService<IPublisher>();
                    await publisher.Publish(new DonationReminderDueEvent(lastTickUtc, nowUtc), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to process donation reminders for window {StartUtc}..{EndUtc}.", lastTickUtc, nowUtc);
                }
                finally
                {
                    lastTickUtc = nowUtc;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal application shutdown.
        }
    }
}
