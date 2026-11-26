using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Attendance;

public sealed record AttendanceDto(
    Guid Id,
    Guid EmployeeId,
    string EmployeeName,
    DateOnly WorkDate,
    AttendanceStatus Status,
    decimal Units,
    Guid? ProjectId,
    string? ProjectName,
    decimal OvertimeHours,
    decimal OvertimeShifts,
    string? Note,
    Guid? CreatedByUserId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record AttendanceRequest(Guid EmployeeId, DateOnly WorkDate, AttendanceStatus Status, Guid? ProjectId, decimal OvertimeHours, decimal OvertimeShifts, string? Note);

public sealed record AttendanceUpdateRequest(AttendanceStatus Status, Guid? ProjectId, decimal OvertimeHours, decimal OvertimeShifts, string? Note);

public sealed record BulkAttendanceRequest(IReadOnlyList<AttendanceRequest> Records, bool OverwriteExisting);

public sealed record BulkAttendanceResult(int Created, int Updated, int Skipped, IReadOnlyList<AttendanceDto> Records);

public sealed class AttendanceListQuery : PagingQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? EmployeeId { get; set; }
    public Guid? ProjectId { get; set; }
    public AttendanceStatus? Status { get; set; }
}

public sealed class AttendanceRequestValidator : AbstractValidator<AttendanceRequest>
{
    public AttendanceRequestValidator()
    {
        RuleFor(x => x.EmployeeId).NotEmpty();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.OvertimeHours).InclusiveBetween(0, 24);
        RuleFor(x => x.OvertimeShifts).InclusiveBetween(0, 3);
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}

public sealed class AttendanceUpdateRequestValidator : AbstractValidator<AttendanceUpdateRequest>
{
    public AttendanceUpdateRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.OvertimeHours).InclusiveBetween(0, 24);
        RuleFor(x => x.OvertimeShifts).InclusiveBetween(0, 3);
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}

public sealed class BulkAttendanceRequestValidator : AbstractValidator<BulkAttendanceRequest>
{
    public BulkAttendanceRequestValidator()
    {
        RuleFor(x => x.Records).NotEmpty().Must(r => r.Count <= 500).WithMessage("At most 500 records per bulk request.");
        RuleForEach(x => x.Records).SetValidator(new AttendanceRequestValidator());
    }
}

public static class AttendanceMapper
{
    public static AttendanceDto ToDto(this AttendanceRecord a, string employeeName, string? projectName) => new(
        a.Id, a.EmployeeId, employeeName, a.WorkDate, a.Status, a.Units, a.ProjectId, projectName, a.OvertimeHours, a.OvertimeShifts, a.Note,
        a.CreatedByUserId, a.CreatedAtUtc, a.UpdatedAtUtc);
}
