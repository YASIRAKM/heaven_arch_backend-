using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeavenArchitecture.Infrastructure.Persistence.Configurations;

public sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> b)
    {
        b.ToTable("Vendors");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.ContactPerson).HasMaxLength(200);
        b.Property(x => x.Phone).HasMaxLength(50);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Category).HasMaxLength(100);
        b.Property(x => x.Gstin).HasMaxLength(20);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.BusinessId, x.Name });
    }
}

public sealed class MaterialBillConfiguration : IEntityTypeConfiguration<MaterialBill>
{
    public void Configure(EntityTypeBuilder<MaterialBill> b)
    {
        b.ToTable("MaterialBills");
        b.Property(x => x.BillNumber).HasMaxLength(60).IsRequired();
        b.Property(x => x.Category).HasMaxLength(100);
        b.Property(x => x.SiteReference).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.VoidReason).HasMaxLength(500);
        b.HasIndex(x => new { x.BusinessId, x.VendorId, x.BillNumber }).IsUnique();
        b.HasIndex(x => new { x.BusinessId, x.ProjectId, x.BillDate });
        b.HasIndex(x => new { x.BusinessId, x.Status });
        b.HasOne(x => x.Vendor).WithMany().HasForeignKey(x => x.VendorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(l => l.MaterialBill).HasForeignKey(l => l.MaterialBillId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MaterialBillLineConfiguration : IEntityTypeConfiguration<MaterialBillLine>
{
    public void Configure(EntityTypeBuilder<MaterialBillLine> b)
    {
        b.ToTable("MaterialBillLines");
        b.Property(x => x.ItemName).HasMaxLength(300).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(20).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
    }
}

public sealed class MaterialReturnConfiguration : IEntityTypeConfiguration<MaterialReturn>
{
    public void Configure(EntityTypeBuilder<MaterialReturn> b)
    {
        b.ToTable("MaterialReturns");
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasIndex(x => new { x.BusinessId, x.MaterialBillId });
        b.HasOne(x => x.MaterialBill).WithMany().HasForeignKey(x => x.MaterialBillId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(l => l.MaterialReturn).HasForeignKey(l => l.MaterialReturnId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MaterialReturnLineConfiguration : IEntityTypeConfiguration<MaterialReturnLine>
{
    public void Configure(EntityTypeBuilder<MaterialReturnLine> b)
    {
        b.ToTable("MaterialReturnLines");
        b.Property(x => x.ItemName).HasMaxLength(300).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(20).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.Rate).HasPrecision(18, 4);
    }
}

public sealed class VendorPaymentConfiguration : IEntityTypeConfiguration<VendorPayment>
{
    public void Configure(EntityTypeBuilder<VendorPayment> b)
    {
        b.ToTable("VendorPayments");
        b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasIndex(x => new { x.BusinessId, x.VendorId, x.PaymentDate });
        b.HasOne(x => x.Vendor).WithMany().HasForeignKey(x => x.VendorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashAccount>().WithMany().HasForeignKey(x => x.CashAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
