using MediatR;
using Microsoft.Extensions.Logging;

namespace HsumChaint.Domain.Features.Notification;

/// <summary>Publishes MediatR notifications sequentially and isolates handler failures.</summary>
public sealed class NotificationPublisher : INotificationPublisher
{
    private readonly ILogger<NotificationPublisher> _logger;

    /// <summary>Initializes the notification publisher.</summary>
    public NotificationPublisher(ILogger<NotificationPublisher> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task Publish(
        IEnumerable<NotificationHandlerExecutor> handlerExecutors,
        INotification notification,
        CancellationToken cancellationToken)
    {
        foreach (var handler in handlerExecutors)
        {
            try
            {
                await handler.HandlerCallback(notification, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Notification handler {Handler} failed for {Event}.",
                    handler.HandlerInstance.GetType().Name,
                    notification.GetType().Name);
            }
        }
    }
}
