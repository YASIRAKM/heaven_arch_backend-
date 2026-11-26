using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeavenArchitecture.Infrastructure.Persistence.Configurations;

public sealed class FileAttachmentConfiguration : IEntityTypeConfiguration<FileAttachment>
{
    public void Configure(EntityTypeBuilder<FileAttachment> b)
    {
        b.ToTable("FileAttachments");
        b.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        b.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        b.Property(x => x.Sha256).HasMaxLength(64);
        b.Property(x => x.OwnerType).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.BusinessId, x.OwnerType, x.OwnerId });
    }
}

public sealed class CaptureRecordConfiguration : IEntityTypeConfiguration<CaptureRecord>
{
    public void Configure(EntityTypeBuilder<CaptureRecord> b)
    {
        b.ToTable("CaptureRecords");
        b.Property(x => x.Transcript).HasColumnType("longtext");
        b.Property(x => x.Provider).HasMaxLength(100);
        b.Property(x => x.OriginalFieldsJson).HasColumnType("longtext");
        b.Property(x => x.ReviewedFieldsJson).HasColumnType("longtext");
        b.Property(x => x.Confidence).HasPrecision(5, 4);
        b.Property(x => x.ProcessingError).HasMaxLength(1000);
        b.Property(x => x.RejectReason).HasMaxLength(500);
        b.HasIndex(x => new { x.BusinessId, x.State });
        b.HasIndex(x => new { x.BusinessId, x.ProjectId });
    }
}

public sealed class SettlementConfiguration : IEntityTypeConfiguration<Settlement>
{
    public void Configure(EntityTypeBuilder<Settlement> b)
    {
        b.ToTable("Settlements");
        b.Property(x => x.SettlementNumber).HasMaxLength(40).IsRequired();
        b.Property(x => x.SnapshotJson).HasColumnType("longtext");
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.BusinessId, x.SettlementNumber }).IsUnique();
        b.HasIndex(x => new { x.BusinessId, x.ProjectId, x.Status });
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ExportJobConfiguration : IEntityTypeConfiguration<ExportJob>
{
    public void Configure(EntityTypeBuilder<ExportJob> b)
    {
        b.ToTable("ExportJobs");
        b.Property(x => x.FiltersJson).HasColumnType("longtext");
        b.Property(x => x.Error).HasMaxLength(1000);
        b.HasIndex(x => new { x.BusinessId, x.CreatedAtUtc });
        b.HasIndex(x => x.ExpiresAtUtc);
    }
}

public sealed class ShareConfiguration : IEntityTypeConfiguration<Share>
{
    public void Configure(EntityTypeBuilder<Share> b)
    {
        b.ToTable("Shares");
        b.Property(x => x.Label).HasMaxLength(200);
        b.HasIndex(x => new { x.BusinessId, x.ExpiresAtUtc });
    }
}
