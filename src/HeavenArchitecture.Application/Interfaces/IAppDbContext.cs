using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Interfaces;

public interface IAppDbContext
{
    // Identity
    DbSet<Business> Businesses { get; }
    DbSet<User> Users { get; }
    DbSet<UserBusinessMembership> Memberships { get; }
    DbSet<ProjectAssignment> ProjectAssignments { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<AuditEvent> AuditEvents { get; }
    DbSet<IdempotencyRecord> IdempotencyRecords { get; }

    // Clients, projects, quotations
    DbSet<Client> Clients { get; }
    DbSet<Project> Projects { get; }
    DbSet<ProjectAttachment> ProjectAttachments { get; }
    DbSet<Quotation> Quotations { get; }
    DbSet<QuotationPhase> QuotationPhases { get; }
    DbSet<QuotationLine> QuotationLines { get; }
    DbSet<ClientAdvance> ClientAdvances { get; }

    // Ledgers
    DbSet<ProjectLedgerEntry> ProjectLedgerEntries { get; }
    DbSet<VendorLedgerEntry> VendorLedgerEntries { get; }
    DbSet<CashAccount> CashAccounts { get; }
    DbSet<CashbookEntry> CashbookEntries { get; }

    // Vendors and bills
    DbSet<Vendor> Vendors { get; }
    DbSet<MaterialBill> MaterialBills { get; }
    DbSet<MaterialBillLine> MaterialBillLines { get; }
    DbSet<MaterialReturn> MaterialReturns { get; }
    DbSet<MaterialReturnLine> MaterialReturnLines { get; }
    DbSet<VendorPayment> VendorPayments { get; }

    // People and payroll
    DbSet<Employee> Employees { get; }
    DbSet<AttendanceRecord> AttendanceRecords { get; }
    DbSet<EmployeeAdvance> EmployeeAdvances { get; }
    DbSet<PayrollDeduction> PayrollDeductions { get; }
    DbSet<PayrollRun> PayrollRuns { get; }
    DbSet<PayrollPayment> PayrollPayments { get; }

    // Operations
    DbSet<Vehicle> Vehicles { get; }
    DbSet<VehicleTransaction> VehicleTransactions { get; }
    DbSet<AssetOrExpense> AssetsAndExpenses { get; }

    // Documents
    DbSet<FileAttachment> FileAttachments { get; }
    DbSet<CaptureRecord> CaptureRecords { get; }
    DbSet<Settlement> Settlements { get; }
    DbSet<ExportJob> ExportJobs { get; }
    DbSet<Share> Shares { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Runs the action inside a database transaction using the provider's execution strategy.</summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default);

    /// <summary>Reloads a tracked entity's values from the database (used after a concurrency conflict).</summary>
    Task ReloadAsync(object entity, CancellationToken ct = default);
}
