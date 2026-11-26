using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeavenArchitecture.Infrastructure.Persistence.Configurations;

public sealed class ClientConfiguration : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> b)
    {
        b.ToTable("Clients");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Place).HasMaxLength(200);
        b.Property(x => x.Phone).HasMaxLength(50);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.BusinessId, x.Name });
    }
}

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("Projects");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Place).HasMaxLength(200);
        b.Property(x => x.GroundFloorSqft).HasPrecision(12, 2);
        b.Property(x => x.FirstFloorSqft).HasPrecision(12, 2);
        b.Property(x => x.TotalSqft).HasPrecision(12, 2);
        b.Property(x => x.DesignerName).HasMaxLength(200);
        b.Property(x => x.ContractorName).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.BusinessId, x.ClientId });
        b.HasIndex(x => new { x.BusinessId, x.Status });
        b.HasOne(x => x.Client).WithMany(c => c.Projects).HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ProjectAttachmentConfiguration : IEntityTypeConfiguration<ProjectAttachment>
{
    public void Configure(EntityTypeBuilder<ProjectAttachment> b)
    {
        b.ToTable("ProjectAttachments");
        b.Property(x => x.Title).HasMaxLength(200);
        b.HasIndex(x => new { x.BusinessId, x.ProjectId });
        b.HasOne(x => x.Project).WithMany(p => p.Attachments).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.FileAttachment).WithMany().HasForeignKey(x => x.FileAttachmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class QuotationConfiguration : IEntityTypeConfiguration<Quotation>
{
    public void Configure(EntityTypeBuilder<Quotation> b)
    {
        b.ToTable("Quotations");
        b.Property(x => x.QuotationNumber).HasMaxLength(40).IsRequired();
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.RejectReason).HasMaxLength(500);
        b.HasIndex(x => new { x.BusinessId, x.QuotationNumber, x.Version }).IsUnique();
        b.HasIndex(x => new { x.BusinessId, x.ProjectId, x.Status });
        b.HasIndex(x => x.RootQuotationId);
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Phases).WithOne(p => p.Quotation).HasForeignKey(p => p.QuotationId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class QuotationPhaseConfiguration : IEntityTypeConfiguration<QuotationPhase>
{
    public void Configure(EntityTypeBuilder<QuotationPhase> b)
    {
        b.ToTable("QuotationPhases");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.HasMany(x => x.Lines).WithOne(l => l.Phase).HasForeignKey(l => l.PhaseId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class QuotationLineConfiguration : IEntityTypeConfiguration<QuotationLine>
{
    public void Configure(EntityTypeBuilder<QuotationLine> b)
    {
        b.ToTable("QuotationLines");
        b.Property(x => x.ItemNo).HasMaxLength(20);
        b.Property(x => x.Description).HasMaxLength(500).IsRequired();
    }
}

public sealed class ClientAdvanceConfiguration : IEntityTypeConfiguration<ClientAdvance>
{
    public void Configure(EntityTypeBuilder<ClientAdvance> b)
    {
        b.ToTable("ClientAdvances");
        b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasIndex(x => new { x.BusinessId, x.ProjectId, x.ReceivedDate });
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashAccount>().WithMany().HasForeignKey(x => x.CashAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
