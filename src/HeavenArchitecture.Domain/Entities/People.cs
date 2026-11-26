using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Entities;

public class Employee : TenantEntity, ISoftDeletable
{
    public string FullName { get; set; } = string.Empty;
    public string? Role { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public DateOnly JoiningDate { get; set; }
    public WageType WageType { get; set; } = WageType.Daily;
    public decimal DailyRate { get; set; }
    /// <summary>Used when <see cref="WageType"/> is Monthly; converted with the business divisor.</summary>
    public decimal MonthlySalary { get; set; }
    public decimal HourlyOtRate { get; set; }
    public decimal ShiftOtRate { get; set; }
    /// <summary>Bank account / UPI id used when paying the employee.</summary>
    public string? PayeeDetails { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
}

public class AttendanceRecord : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public DateOnly WorkDate { get; set; }
    public AttendanceStatus Status { get; set; }
    /// <summary>Payable units under the business policy at entry time (FullDay 1, HalfDay 0.5, …).</summary>
    public decimal Units { get; set; }
    /// <summary>Optional project the day's labour is allocated to.</summary>
    public Guid? ProjectId { get; set; }
    public decimal OvertimeHours { get; set; }
    public decimal OvertimeShifts { get; set; }
    public string? Note { get; set; }

    public Employee Employee { get; set; } = null!;
    public Project? Project { get; set; }
}

public class EmployeeAdvance : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public DateOnly AdvanceDate { get; set; }
    public decimal Amount { get; set; }
    public string? Reason { get; set; }
    public AdvanceStatus Status { get; set; } = AdvanceStatus.Open;
    public Guid CashAccountId { get; set; }
    /// <summary>Payroll payment that recovers this advance (set at generation, final when paid).</summary>
    public Guid? RecoveredInPaymentId { get; set; }

    public Employee Employee { get; set; } = null!;
}

/// <summary>Approved deduction (not an advance) applied to the payment covering its date.</summary>
public class PayrollDeduction : TenantEntity
{
    public Guid EmployeeId { get; set; }
    public DateOnly DeductionDate { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public bool IsApproved { get; set; } = true;
    public Guid? AppliedToPaymentId { get; set; }

    public Employee Employee { get; set; } = null!;
}

public class PayrollRun : TenantEntity
{
    public DateOnly WeekStart { get; set; }
    public DateOnly WeekEnd { get; set; }
    public PayrollRunStatus Status { get; set; } = PayrollRunStatus.Draft;
    public decimal TotalRegularPay { get; set; }
    public decimal TotalOtPay { get; set; }
    public decimal TotalAdvances { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal TotalNetPay { get; set; }
    public DateTime GeneratedAtUtc { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public string? Notes { get; set; }

    public ICollection<PayrollPayment> Payments { get; set; } = new List<PayrollPayment>();
}

/// <summary>Immutable payroll snapshot for one employee in one run. Later wage edits never change it.</summary>
public class PayrollPayment : TenantEntity
{
    public Guid PayrollRunId { get; set; }
    public Guid EmployeeId { get; set; }

    public string EmployeeNameSnapshot { get; set; } = string.Empty;
    public WageType WageTypeSnapshot { get; set; }
    public decimal DailyRateSnapshot { get; set; }
    public decimal HourlyOtRateSnapshot { get; set; }
    public decimal ShiftOtRateSnapshot { get; set; }
    public string? PayeeDetailsSnapshot { get; set; }
    /// <summary>JSON array of attendance record ids used for this payment.</summary>
    public string AttendanceIdsJson { get; set; } = "[]";
    /// <summary>JSON array of { projectId, units, overtimeHours, overtimeShifts } for labour allocation.</summary>
    public string AllocationJson { get; set; } = "[]";

    public decimal PayableUnits { get; set; }
    public decimal RegularPay { get; set; }
    public decimal OvertimeHours { get; set; }
    public decimal OvertimeShifts { get; set; }
    public decimal OtPay { get; set; }
    public decimal GrossPay { get; set; }
    public decimal Advances { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetPay { get; set; }
    public string? CalculationNotes { get; set; }

    public PayrollPaymentStatus Status { get; set; } = PayrollPaymentStatus.Pending;
    public DateTime? PaidAtUtc { get; set; }
    public DateOnly? PaidDate { get; set; }
    public PaymentMode? PaymentMode { get; set; }
    public Guid? CashAccountId { get; set; }
    public string? PaymentReference { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public string? CancelReason { get; set; }

    public PayrollRun PayrollRun { get; set; } = null!;
    public Employee Employee { get; set; } = null!;
}
