using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeavenArchitecture.Infrastructure.Persistence.Configurations;

public sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.ToTable("Employees");
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Role).HasMaxLength(100);
        b.Property(x => x.Phone).HasMaxLength(50);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.PayeeDetails).HasMaxLength(300);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.BusinessId, x.IsActive, x.FullName });
    }
}

public sealed class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> b)
    {
        b.ToTable("AttendanceRecords");
        b.Property(x => x.Units).HasPrecision(4, 2);
        b.Property(x => x.OvertimeHours).HasPrecision(6, 2);
        b.Property(x => x.OvertimeShifts).HasPrecision(4, 2);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasIndex(x => new { x.BusinessId, x.EmployeeId, x.WorkDate }).IsUnique();
        b.HasIndex(x => new { x.BusinessId, x.ProjectId, x.WorkDate });
        b.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class EmployeeAdvanceConfiguration : IEntityTypeConfiguration<EmployeeAdvance>
{
    public void Configure(EntityTypeBuilder<EmployeeAdvance> b)
    {
        b.ToTable("EmployeeAdvances");
        b.Property(x => x.Reason).HasMaxLength(300);
        b.HasIndex(x => new { x.BusinessId, x.EmployeeId, x.Status });
        b.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashAccount>().WithMany().HasForeignKey(x => x.CashAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PayrollDeductionConfiguration : IEntityTypeConfiguration<PayrollDeduction>
{
    public void Configure(EntityTypeBuilder<PayrollDeduction> b)
    {
        b.ToTable("PayrollDeductions");
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.BusinessId, x.EmployeeId, x.DeductionDate });
        b.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PayrollRunConfiguration : IEntityTypeConfiguration<PayrollRun>
{
    public void Configure(EntityTypeBuilder<PayrollRun> b)
    {
        b.ToTable("PayrollRuns");
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasIndex(x => new { x.BusinessId, x.WeekStart, x.Status });
        b.HasMany(x => x.Payments).WithOne(p => p.PayrollRun).HasForeignKey(p => p.PayrollRunId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PayrollPaymentConfiguration : IEntityTypeConfiguration<PayrollPayment>
{
    public void Configure(EntityTypeBuilder<PayrollPayment> b)
    {
        b.ToTable("PayrollPayments");
        b.Property(x => x.EmployeeNameSnapshot).HasMaxLength(200).IsRequired();
        b.Property(x => x.PayeeDetailsSnapshot).HasMaxLength(300);
        b.Property(x => x.AttendanceIdsJson).HasColumnType("longtext");
        b.Property(x => x.AllocationJson).HasColumnType("longtext");
        b.Property(x => x.PayableUnits).HasPrecision(8, 2);
        b.Property(x => x.OvertimeHours).HasPrecision(8, 2);
        b.Property(x => x.OvertimeShifts).HasPrecision(8, 2);
        b.Property(x => x.CalculationNotes).HasMaxLength(1000);
        b.Property(x => x.PaymentReference).HasMaxLength(200);
        b.Property(x => x.CancelReason).HasMaxLength(500);
        b.HasIndex(x => new { x.PayrollRunId, x.EmployeeId });
        b.HasIndex(x => new { x.BusinessId, x.Status });
        b.HasOne(x => x.Employee).WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}
