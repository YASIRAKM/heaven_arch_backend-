using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeavenArchitecture.Infrastructure.Persistence.Configurations;

public sealed class ProjectLedgerEntryConfiguration : IEntityTypeConfiguration<ProjectLedgerEntry>
{
    public void Configure(EntityTypeBuilder<ProjectLedgerEntry> b)
    {
        b.ToTable("ProjectLedgerEntries");
        b.Property(x => x.SourceType).HasMaxLength(50).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.BusinessId, x.ProjectId, x.EntryDate });
        b.HasIndex(x => new { x.SourceType, x.SourceId });
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class VendorLedgerEntryConfiguration : IEntityTypeConfiguration<VendorLedgerEntry>
{
    public void Configure(EntityTypeBuilder<VendorLedgerEntry> b)
    {
        b.ToTable("VendorLedgerEntries");
        b.Property(x => x.SourceType).HasMaxLength(50).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.BusinessId, x.VendorId, x.EntryDate });
        b.HasIndex(x => new { x.SourceType, x.SourceId });
        b.HasOne(x => x.Vendor).WithMany().HasForeignKey(x => x.VendorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CashAccountConfiguration : IEntityTypeConfiguration<CashAccount>
{
    public void Configure(EntityTypeBuilder<CashAccount> b)
    {
        b.ToTable("CashAccounts");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.BusinessId, x.Name }).IsUnique();
    }
}

public sealed class CashbookEntryConfiguration : IEntityTypeConfiguration<CashbookEntry>
{
    public void Configure(EntityTypeBuilder<CashbookEntry> b)
    {
        b.ToTable("CashbookEntries");
        b.Property(x => x.SourceType).HasMaxLength(50).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.BusinessId, x.CashAccountId, x.EntryDate });
        b.HasIndex(x => new { x.SourceType, x.SourceId });
        b.HasOne(x => x.CashAccount).WithMany().HasForeignKey(x => x.CashAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
