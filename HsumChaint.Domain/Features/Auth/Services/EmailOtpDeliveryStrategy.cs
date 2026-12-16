using System;
using System.Threading;
using System.Threading.Tasks;
using HsumChaint.Domain.Features.Auth.ServiceInterfaces;

namespace HsumChaint.Domain.Features.Auth.Services;

/// <summary>
/// OTP delivery strategy that validates email destinations and dispatches codes via <see cref="IEmailSender"/>.
/// </summary>
public sealed class EmailOtpDeliveryStrategy : IOtpDeliveryStrategy
{
    private readonly IEmailSender _emailSender;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOtpDeliveryStrategy"/> class.
    /// </summary>
    /// <param name="emailSender">The email sender used to dispatch OTP messages.</param>
    public EmailOtpDeliveryStrategy(IEmailSender emailSender)
    {
        _emailSender = emailSender;
    }

    /// <inheritdoc />
    public string Channel => OtpChannels.Email;

    /// <inheritdoc />
    public bool IsDestinationValid(string destination)
    {
        return !string.IsNullOrWhiteSpace(destination) && destination.Contains('@');
    }

    /// <inheritdoc />
    public Task SendOtpAsync(string destination, string otp, DateTime expiresAt, string purpose, CancellationToken cancellationToken = default)
    {
        return _emailSender.SendOtpAsync(destination, otp, expiresAt, purpose, cancellationToken);
    }
}
