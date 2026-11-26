using HeavenArchitecture.Application.Interfaces;

namespace HeavenArchitecture.Infrastructure.Services;

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

public sealed class LoggingEmailSender : IEmailSender
{
    private readonly Microsoft.Extensions.Logging.ILogger<LoggingEmailSender> _log;

    public LoggingEmailSender(Microsoft.Extensions.Logging.ILogger<LoggingEmailSender> log) => _log = log;

    public Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        // Development stand-in: no SMTP configured. Replace with a real sender before production.
        Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(_log, "EMAIL to {To} | {Subject} | {Body}", to, subject, body);
        return Task.CompletedTask;
    }
}
