using HeavenArchitecture.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HeavenArchitecture.Infrastructure.Persistence.Configurations;

public sealed class BusinessConfiguration : IEntityTypeConfiguration<Business>
{
    public void Configure(EntityTypeBuilder<Business> b)
    {
        b.ToTable("Businesses");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(50);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.HalfDayUnits).HasPrecision(4, 2);
        b.Property(x => x.LeaveUnits).HasPrecision(4, 2);
        b.Property(x => x.MonthlyToDailyDivisor).HasPrecision(6, 2);
        b.Property(x => x.QuotationNumberPrefix).HasMaxLength(10).IsRequired();
        b.Property(x => x.SettlementNumberPrefix).HasMaxLength(10).IsRequired();
        b.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
    }
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.Property(x => x.Email).HasMaxLength(256).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(50);
        b.Property(x => x.PasswordHash).HasMaxLength(500);
        b.Property(x => x.GoogleSubject).HasMaxLength(100);
        b.Property(x => x.PasswordResetTokenHash).HasMaxLength(128);
        b.HasIndex(x => x.Email).IsUnique();
        b.HasIndex(x => x.GoogleSubject).IsUnique();
    }
}

public sealed class MembershipConfiguration : IEntityTypeConfiguration<UserBusinessMembership>
{
    public void Configure(EntityTypeBuilder<UserBusinessMembership> b)
    {
        b.ToTable("UserBusinessMemberships");
        b.HasIndex(x => new { x.UserId, x.BusinessId }).IsUnique();
        b.HasOne(x => x.User).WithMany(u => u.Memberships).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Business).WithMany(bu => bu.Memberships).HasForeignKey(x => x.BusinessId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ProjectAssignmentConfiguration : IEntityTypeConfiguration<ProjectAssignment>
{
    public void Configure(EntityTypeBuilder<ProjectAssignment> b)
    {
        b.ToTable("ProjectAssignments");
        b.HasIndex(x => new { x.ProjectId, x.UserId }).IsUnique();
        b.HasIndex(x => new { x.BusinessId, x.UserId });
        b.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
        b.Property(x => x.DeviceId).HasMaxLength(100);
        b.Property(x => x.CreatedByIp).HasMaxLength(64);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => new { x.UserId, x.FamilyId });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> b)
    {
        b.ToTable("AuditEvents");
        b.Property(x => x.Action).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(64).IsRequired();
        b.Property(x => x.BeforeJson).HasColumnType("longtext");
        b.Property(x => x.AfterJson).HasColumnType("longtext");
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.TraceId).HasMaxLength(100);
        b.HasIndex(x => new { x.BusinessId, x.EntityType, x.EntityId });
        b.HasIndex(x => new { x.BusinessId, x.CreatedAtUtc });
    }
}

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> b)
    {
        b.ToTable("IdempotencyRecords");
        b.Property(x => x.Key).HasColumnName("IdempotencyKey").HasMaxLength(200).IsRequired();
        b.Property(x => x.Route).HasMaxLength(300).IsRequired();
        b.Property(x => x.RequestHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.ResponseBody).HasColumnType("longtext");
        b.HasIndex(x => new { x.BusinessId, x.Key }).IsUnique();
        b.HasIndex(x => x.ExpiresAtUtc);
    }
}
