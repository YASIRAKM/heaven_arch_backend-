using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeavenArchitecture.Infrastructure.Persistence.Configurations;

public sealed class VehicleConfiguration : IEntityTypeConfiguration<Vehicle>
{
    public void Configure(EntityTypeBuilder<Vehicle> b)
    {
        b.ToTable("Vehicles");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.VehicleType).HasMaxLength(100);
        b.Property(x => x.RegistrationNumber).HasMaxLength(50).IsRequired();
        b.Property(x => x.Model).HasMaxLength(200);
        b.Property(x => x.OperatorName).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.BusinessId, x.RegistrationNumber }).IsUnique();
        b.HasOne(x => x.OperatorEmployee).WithMany().HasForeignKey(x => x.OperatorEmployeeId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class VehicleTransactionConfiguration : IEntityTypeConfiguration<VehicleTransaction>
{
    public void Configure(EntityTypeBuilder<VehicleTransaction> b)
    {
        b.ToTable("VehicleTransactions");
        b.Property(x => x.Description).HasMaxLength(1000);
        b.HasIndex(x => new { x.BusinessId, x.VehicleId, x.TransactionDate });
        b.HasIndex(x => new { x.BusinessId, x.ProjectId });
        b.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashAccount>().WithMany().HasForeignKey(x => x.CashAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AssetOrExpenseConfiguration : IEntityTypeConfiguration<AssetOrExpense>
{
    public void Configure(EntityTypeBuilder<AssetOrExpense> b)
    {
        b.ToTable("AssetsAndExpenses");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Category).HasMaxLength(100).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.VendorName).HasMaxLength(200);
        b.Property(x => x.Condition).HasMaxLength(100);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.VoidReason).HasMaxLength(500);
        b.HasIndex(x => new { x.BusinessId, x.Kind, x.EntryDate });
        b.HasIndex(x => new { x.BusinessId, x.ProjectId });
        b.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Vendor>().WithMany().HasForeignKey(x => x.VendorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Vehicle>().WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.SetNull);
    }
}
