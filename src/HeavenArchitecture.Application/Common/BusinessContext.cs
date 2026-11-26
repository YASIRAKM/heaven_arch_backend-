using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Common;

/// <summary>Per-request cached view of the caller's business: settings, timezone-aware "today", default accounts.</summary>
public sealed class BusinessContext
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private Business? _business;

    public BusinessContext(IAppDbContext db, ICurrentUser user, IClock clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public async Task<Business> GetAsync(CancellationToken ct)
    {
        if (_business is not null) return _business;
        var id = _user.RequireBusinessId();
        _business = await _db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException("Business", id);
        return _business;
    }

    public async Task<AttendancePolicy> PolicyAsync(CancellationToken ct)
    {
        var b = await GetAsync(ct);
        return new AttendancePolicy(b.HalfDayUnits, b.LeaveUnits, b.MonthlyToDailyDivisor);
    }

    /// <summary>Today in the business timezone (report boundaries and defaults use local dates).</summary>
    public async Task<DateOnly> TodayAsync(CancellationToken ct)
    {
        var b = await GetAsync(ct);
        return LocalDate(_clock.UtcNow, b.TimeZoneId);
    }

    public static DateOnly LocalDate(DateTime utcNow, string timeZoneId)
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), tz));
        }
        catch (TimeZoneNotFoundException)
        {
            return DateOnly.FromDateTime(utcNow);
        }
    }

    /// <summary>Resolves an explicit account or falls back to the default (or first active) account.</summary>
    public async Task<CashAccount> ResolveAccountAsync(Guid? accountId, CancellationToken ct)
    {
        if (accountId is { } id)
            return await _db.CashAccounts.FirstOrDefaultAsync(a => a.Id == id && a.IsActive, ct) ?? throw new NotFoundException("Cash account", id);
        return await _db.CashAccounts.Where(a => a.IsActive).OrderByDescending(a => a.IsDefault).ThenBy(a => a.CreatedAtUtc).FirstOrDefaultAsync(ct)
            ?? throw new BusinessRuleException("No cash or bank account exists. Create one under /api/v1/cash-accounts first.");
    }
}
