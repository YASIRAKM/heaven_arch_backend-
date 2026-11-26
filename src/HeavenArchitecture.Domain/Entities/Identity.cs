using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Entities;

/// <summary>A tenant. Every operational record belongs to exactly one business.</summary>
public class Business : Entity
{
    public string Name { get; set; } = string.Empty;
    public string Currency { get; set; } = "INR";
    public string TimeZoneId { get; set; } = "Asia/Kolkata";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public bool IsActive { get; set; } = true;

    // Payroll policy (business-configurable; confirm before production)
    public DayOfWeek WeekStartsOn { get; set; } = DayOfWeek.Monday;
    public decimal HalfDayUnits { get; set; } = 0.5m;
    /// <summary>Units paid for a Leave day. 0 = unpaid leave.</summary>
    public decimal LeaveUnits { get; set; }
    /// <summary>Divisor converting a monthly salary to a daily rate.</summary>
    public decimal MonthlyToDailyDivisor { get; set; } = 26m;

    // Server-side document numbering
    public string QuotationNumberPrefix { get; set; } = "QT";
    public int NextQuotationSequence { get; set; } = 1;
    public string SettlementNumberPrefix { get; set; } = "ST";
    public int NextSettlementSequence { get; set; } = 1;

    /// <summary>Optimistic concurrency token so number sequences are never handed out twice.</summary>
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();

    public ICollection<UserBusinessMembership> Memberships { get; set; } = new List<UserBusinessMembership>();
}

public class User : Entity
{
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    /// <summary>Empty for Google-only accounts.</summary>
    public string PasswordHash { get; set; } = string.Empty;
    public bool EmailConfirmed { get; set; }
    public string? GoogleSubject { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAtUtc { get; set; }
    public string? PasswordResetTokenHash { get; set; }
    public DateTime? PasswordResetExpiresAtUtc { get; set; }

    public ICollection<UserBusinessMembership> Memberships { get; set; } = new List<UserBusinessMembership>();
}

public class UserBusinessMembership : Entity
{
    public Guid UserId { get; set; }
    public Guid BusinessId { get; set; }
    public UserRole Role { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;

    public User User { get; set; } = null!;
    public Business Business { get; set; } = null!;
}

/// <summary>Grants a SiteSupervisor or Viewer access to one project.</summary>
public class ProjectAssignment : TenantEntity
{
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }

    public Project Project { get; set; } = null!;
    public User User { get; set; } = null!;
}

public class RefreshToken : Entity
{
    public Guid UserId { get; set; }
    public Guid BusinessId { get; set; }
    /// <summary>SHA-256 of the opaque token handed to the client.</summary>
    public string TokenHash { get; set; } = string.Empty;
    /// <summary>All tokens in a rotation chain share a family; reuse of a revoked token revokes the family.</summary>
    public Guid FamilyId { get; set; }
    public string? DeviceId { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? CreatedByIp { get; set; }
}

public class AuditEvent : TenantEntity
{
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public string? Reason { get; set; }
    public string? TraceId { get; set; }
}

public class IdempotencyRecord : TenantEntity
{
    public string Key { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public string ResponseBody { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
}
