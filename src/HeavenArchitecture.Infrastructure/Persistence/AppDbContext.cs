using System.Linq.Expressions;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Infrastructure.Persistence;

public class AppDbContext : DbContext, IAppDbContext
{
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser, IClock clock) : base(options)
    {
        _currentUser = currentUser;
        _clock = clock;
    }

    /// <summary>Evaluated per query so share links and tests can switch tenant context at runtime.</summary>
    public Guid CurrentBusinessId => _currentUser.BusinessId ?? Guid.Empty;

    // Identity
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserBusinessMembership> Memberships => Set<UserBusinessMembership>();
    public DbSet<ProjectAssignment> ProjectAssignments => Set<ProjectAssignment>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    // Clients, projects, quotations
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectAttachment> ProjectAttachments => Set<ProjectAttachment>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<QuotationPhase> QuotationPhases => Set<QuotationPhase>();
    public DbSet<QuotationLine> QuotationLines => Set<QuotationLine>();
    public DbSet<ClientAdvance> ClientAdvances => Set<ClientAdvance>();

    // Ledgers
    public DbSet<ProjectLedgerEntry> ProjectLedgerEntries => Set<ProjectLedgerEntry>();
    public DbSet<VendorLedgerEntry> VendorLedgerEntries => Set<VendorLedgerEntry>();
    public DbSet<CashAccount> CashAccounts => Set<CashAccount>();
    public DbSet<CashbookEntry> CashbookEntries => Set<CashbookEntry>();

    // Vendors and bills
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<MaterialBill> MaterialBills => Set<MaterialBill>();
    public DbSet<MaterialBillLine> MaterialBillLines => Set<MaterialBillLine>();
    public DbSet<MaterialReturn> MaterialReturns => Set<MaterialReturn>();
    public DbSet<MaterialReturnLine> MaterialReturnLines => Set<MaterialReturnLine>();
    public DbSet<VendorPayment> VendorPayments => Set<VendorPayment>();

    // People and payroll
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<EmployeeAdvance> EmployeeAdvances => Set<EmployeeAdvance>();
    public DbSet<PayrollDeduction> PayrollDeductions => Set<PayrollDeduction>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<PayrollPayment> PayrollPayments => Set<PayrollPayment>();

    // Operations
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleTransaction> VehicleTransactions => Set<VehicleTransaction>();
    public DbSet<AssetOrExpense> AssetsAndExpenses => Set<AssetOrExpense>();

    // Documents
    public DbSet<FileAttachment> FileAttachments => Set<FileAttachment>();
    public DbSet<CaptureRecord> CaptureRecords => Set<CaptureRecord>();
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();
    public DbSet<Share> Shares => Set<Share>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(18, 2);
        builder.Properties<string>().HaveMaxLength(500);
        builder.Properties<DateTime>().HaveColumnType("datetime(6)").HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateTime?>().HaveColumnType("datetime(6)").HaveConversion<UtcDateTimeConverter>();
        builder.Properties<DateOnly>().HaveColumnType("date").HaveConversion<DateOnlyToDateTimeConverter>();
        builder.Properties<DateOnly?>().HaveColumnType("date").HaveConversion<DateOnlyToDateTimeConverter>();

        // Every domain enum (and DayOfWeek) is stored as a readable string.
        var enums = typeof(UserRole).Assembly.GetTypes().Where(t => t.IsEnum && t.Namespace == typeof(UserRole).Namespace).Append(typeof(DayOfWeek));
        foreach (var enumType in enums)
        {
            builder.Properties(enumType).HaveConversion<string>().HaveMaxLength(40);
            builder.Properties(typeof(Nullable<>).MakeGenericType(enumType)).HaveConversion<string>().HaveMaxLength(40);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clr = entityType.ClrType;

            // Ids are assigned in the Entity constructor, never by the database. Declaring that lets EF
            // recognise new children added through a tracked parent's navigation as inserts.
            if (typeof(Entity).IsAssignableFrom(clr))
                modelBuilder.Entity(clr).Property(nameof(Entity.Id)).ValueGeneratedNever();

            var isTenant = typeof(ITenantEntity).IsAssignableFrom(clr);
            var isSoft = typeof(ISoftDeletable).IsAssignableFrom(clr);
            if (!isTenant && !isSoft) continue;

            var method = typeof(AppDbContext).GetMethod(nameof(ApplyFilters), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .MakeGenericMethod(clr);
            method.Invoke(this, new object[] { modelBuilder, isTenant, isSoft });
        }
    }

    private void ApplyFilters<TEntity>(ModelBuilder modelBuilder, bool isTenant, bool isSoft) where TEntity : class
    {
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        Expression? body = null;

        if (isTenant)
        {
            // e.BusinessId == this.CurrentBusinessId  (instance member → evaluated per query)
            var businessId = Expression.Property(parameter, nameof(ITenantEntity.BusinessId));
            var current = Expression.Property(Expression.Constant(this), nameof(CurrentBusinessId));
            body = Expression.Equal(businessId, current);
        }
        if (isSoft)
        {
            var notDeleted = Expression.Not(Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted)));
            body = body is null ? notDeleted : Expression.AndAlso(body, notDeleted);
        }

        modelBuilder.Entity<TEntity>().HasQueryFilter(Expression.Lambda<Func<TEntity, bool>>(body!, parameter));
        if (isTenant)
            modelBuilder.Entity<TEntity>().HasIndex(nameof(ITenantEntity.BusinessId));
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Stamp();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        Stamp();
        return base.SaveChanges();
    }

    private void Stamp()
    {
        var now = _clock.UtcNow;
        var userId = _currentUser.UserId;
        var businessId = _currentUser.BusinessId;

        foreach (var entry in ChangeTracker.Entries<Entity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAtUtc = entry.Entity.CreatedAtUtc == default ? now : entry.Entity.CreatedAtUtc;
                    entry.Entity.UpdatedAtUtc = now;
                    entry.Entity.CreatedByUserId ??= userId;
                    entry.Entity.UpdatedByUserId = userId;
                    if (entry.Entity is ITenantEntity tenant && tenant.BusinessId == Guid.Empty)
                    {
                        tenant.BusinessId = businessId
                            ?? throw new InvalidOperationException($"Cannot save {entry.Metadata.ClrType.Name} without a business context.");
                    }
                    break;

                case EntityState.Modified:
                    entry.Entity.UpdatedAtUtc = now;
                    entry.Entity.UpdatedByUserId = userId;
                    entry.Property(e => e.CreatedAtUtc).IsModified = false;
                    entry.Property(e => e.CreatedByUserId).IsModified = false;
                    if (entry.Entity is ITenantEntity)
                        entry.Property(nameof(ITenantEntity.BusinessId)).IsModified = false;
                    break;
            }
        }
    }

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        if (Database.CurrentTransaction is not null)
            return await action(ct);

        var strategy = Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await Database.BeginTransactionAsync(ct);
            var result = await action(ct);
            await tx.CommitAsync(ct);
            return result;
        });
    }

    public Task ReloadAsync(object entity, CancellationToken ct = default) => Entry(entity).ReloadAsync(ct);
}
