using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Attendance;

/// <summary>
/// One record per business + employee + work date. Units come from the business attendance policy at entry time.
/// Records covered by an approved or paid payroll run are locked; edits are always audited.
/// </summary>
public sealed class AttendanceService
{
    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly BusinessContext _business;
    private readonly ProjectAccessService _access;
    private readonly LedgerPostingService _ledger;

    public AttendanceService(IAppDbContext db, IAuditService audit, BusinessContext business, ProjectAccessService access, LedgerPostingService ledger)
    {
        _db = db;
        _audit = audit;
        _business = business;
        _access = access;
        _ledger = ledger;
    }

    public async Task<PagedResult<AttendanceDto>> ListAsync(AttendanceListQuery query, CancellationToken ct)
    {
        var q = _db.AttendanceRecords.AsNoTracking().Include(a => a.Employee).Include(a => a.Project).AsQueryable();
        if (query.From is { } from) q = q.Where(a => a.WorkDate >= from);
        if (query.To is { } to) q = q.Where(a => a.WorkDate <= to);
        if (query.EmployeeId is { } emp) q = q.Where(a => a.EmployeeId == emp);
        if (query.ProjectId is { } pid) q = q.Where(a => a.ProjectId == pid);
        if (query.Status is { } st) q = q.Where(a => a.Status == st);
        var allowed = await _access.AllowedProjectIdsAsync(ct);
        if (allowed is not null) q = q.Where(a => a.ProjectId != null && allowed.Contains(a.ProjectId.Value));

        var page = await q.OrderByDescending(a => a.WorkDate).ThenBy(a => a.Employee.FullName).ToPagedAsync(query, ct);
        return page.Map(a => a.ToDto(a.Employee.FullName, a.Project?.Name));
    }

    public async Task<AttendanceDto> GetAsync(Guid id, CancellationToken ct)
    {
        var a = await _db.AttendanceRecords.AsNoTracking().Include(x => x.Employee).Include(x => x.Project).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Attendance record", id);
        await _access.EnsureCanAccessAsync(a.ProjectId, ct);
        return a.ToDto(a.Employee.FullName, a.Project?.Name);
    }

    public async Task<AttendanceDto> CreateAsync(AttendanceRequest request, CancellationToken ct)
    {
        var employee = await RequireEmployeeAsync(request.EmployeeId, ct);
        var project = await CheckProjectAsync(request.ProjectId, ct);
        if (await _db.AttendanceRecords.AnyAsync(a => a.EmployeeId == request.EmployeeId && a.WorkDate == request.WorkDate, ct))
            throw ConflictException.Duplicate($"Attendance for {employee.FullName} on {request.WorkDate:yyyy-MM-dd} already exists. Edit the existing record instead.");

        var policy = await _business.PolicyAsync(ct);
        var a = new AttendanceRecord
        {
            EmployeeId = request.EmployeeId,
            WorkDate = request.WorkDate,
            Status = request.Status,
            Units = AttendanceUnits.For(request.Status, policy),
            ProjectId = request.ProjectId,
            OvertimeHours = request.OvertimeHours,
            OvertimeShifts = request.OvertimeShifts,
            Note = request.Note?.Trim()
        };
        _db.AttendanceRecords.Add(a);
        await _db.SaveChangesAsync(ct);
        return a.ToDto(employee.FullName, project?.Name);
    }

    public async Task<AttendanceDto> UpdateAsync(Guid id, AttendanceUpdateRequest request, CancellationToken ct)
    {
        var a = await _db.AttendanceRecords.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Attendance record", id);
        await _access.EnsureCanAccessAsync(a.ProjectId, ct);
        var project = await CheckProjectAsync(request.ProjectId, ct);
        await EnsureNotLockedAsync(a, ct);

        var policy = await _business.PolicyAsync(ct);
        var before = new { a.Status, a.Units, a.ProjectId, a.OvertimeHours, a.OvertimeShifts };
        a.Status = request.Status;
        a.Units = AttendanceUnits.For(request.Status, policy);
        a.ProjectId = request.ProjectId;
        a.OvertimeHours = request.OvertimeHours;
        a.OvertimeShifts = request.OvertimeShifts;
        a.Note = request.Note?.Trim();
        _audit.Record("attendance.edited", nameof(AttendanceRecord), a.Id, before, new { a.Status, a.Units, a.ProjectId, a.OvertimeHours, a.OvertimeShifts });
        await _db.SaveChangesAsync(ct);
        return a.ToDto(a.Employee.FullName, project?.Name);
    }

    public async Task<BulkAttendanceResult> BulkAsync(BulkAttendanceRequest request, CancellationToken ct)
    {
        var policy = await _business.PolicyAsync(ct);
        var employeeIds = request.Records.Select(r => r.EmployeeId).Distinct().ToList();
        var employees = await _db.Employees.Where(e => employeeIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
        var missing = employeeIds.Where(id => !employees.ContainsKey(id)).ToList();
        if (missing.Count > 0) throw new NotFoundException($"Employees not found: {string.Join(", ", missing)}");
        var projectNames = new Dictionary<Guid, string>();
        foreach (var pid in request.Records.Where(r => r.ProjectId != null).Select(r => r.ProjectId!.Value).Distinct())
            projectNames[pid] = (await CheckProjectAsync(pid, ct))!.Name;

        var dates = request.Records.Select(r => r.WorkDate).Distinct().ToList();
        var existing = await _db.AttendanceRecords.Where(a => employeeIds.Contains(a.EmployeeId) && dates.Contains(a.WorkDate)).ToListAsync(ct);

        int created = 0, updated = 0, skipped = 0;
        var output = new List<AttendanceRecord>();
        foreach (var r in request.Records.DistinctBy(r => (r.EmployeeId, r.WorkDate)))
        {
            var match = existing.FirstOrDefault(a => a.EmployeeId == r.EmployeeId && a.WorkDate == r.WorkDate);
            if (match is null)
            {
                match = new AttendanceRecord { EmployeeId = r.EmployeeId, WorkDate = r.WorkDate };
                _db.AttendanceRecords.Add(match);
                created++;
            }
            else if (!request.OverwriteExisting)
            {
                skipped++;
                output.Add(match);
                continue;
            }
            else
            {
                await EnsureNotLockedAsync(match, ct);
                _audit.Record("attendance.edited", nameof(AttendanceRecord), match.Id, new { match.Status, match.ProjectId }, new { r.Status, r.ProjectId });
                updated++;
            }
            match.Status = r.Status;
            match.Units = AttendanceUnits.For(r.Status, policy);
            match.ProjectId = r.ProjectId;
            match.OvertimeHours = r.OvertimeHours;
            match.OvertimeShifts = r.OvertimeShifts;
            match.Note = r.Note?.Trim();
            output.Add(match);
        }

        await _db.SaveChangesAsync(ct);
        return new BulkAttendanceResult(created, updated, skipped,
            output.Select(a => a.ToDto(employees[a.EmployeeId].FullName, a.ProjectId is { } p ? projectNames.GetValueOrDefault(p) : null)).ToList());
    }

    private async Task EnsureNotLockedAsync(AttendanceRecord a, CancellationToken ct)
    {
        var locked = await _db.PayrollPayments.AnyAsync(p => p.EmployeeId == a.EmployeeId && p.Status != PayrollPaymentStatus.Cancelled
            && (p.PayrollRun.Status == PayrollRunStatus.Approved || p.PayrollRun.Status == PayrollRunStatus.Paid)
            && p.PayrollRun.WeekStart <= a.WorkDate && p.PayrollRun.WeekEnd >= a.WorkDate, ct);
        if (locked) throw new InvalidStateException("This attendance is part of an approved payroll run and cannot be changed. Cancel the payment first.");
    }

    private async Task<Project?> CheckProjectAsync(Guid? projectId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        return projectId is { } id ? await _ledger.EnsureProjectOpenAsync(id, ct) : null;
    }

    private async Task<Employee> RequireEmployeeAsync(Guid id, CancellationToken ct)
    {
        var e = await _db.Employees.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Employee", id);
        if (!e.IsActive) throw new InvalidStateException($"{e.FullName} is inactive.");
        return e;
    }
}
