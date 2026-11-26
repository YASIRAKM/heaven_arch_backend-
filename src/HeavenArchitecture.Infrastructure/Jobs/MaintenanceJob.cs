using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HeavenArchitecture.Infrastructure.Jobs;

/// <summary>
/// Periodic housekeeping across all businesses: removes expired idempotency records and marks expired export jobs.
/// Runs every 6 hours; failures are logged and retried on the next cycle.
/// </summary>
public sealed class MaintenanceJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<MaintenanceJob> _log;

    public MaintenanceJob(IServiceScopeFactory scopes, ILogger<MaintenanceJob> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                _log.LogError(ex, "MaintenanceJob failed.");
            }
            try { await Task.Delay(TimeSpan.FromHours(6), stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var removed = await db.IdempotencyRecords.IgnoreQueryFilters().Where(r => r.ExpiresAtUtc < now).ExecuteDeleteAsync(ct);
        var expired = await db.ExportJobs.IgnoreQueryFilters().Where(j => j.Status == ExportStatus.Completed && j.ExpiresAtUtc < now)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, ExportStatus.Expired), ct);
        if (removed + expired > 0) _log.LogInformation("Maintenance: removed {Idem} idempotency record(s), expired {Exports} export(s).", removed, expired);
    }
}
