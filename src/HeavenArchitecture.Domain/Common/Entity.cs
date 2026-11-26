namespace HeavenArchitecture.Domain.Common;

/// <summary>Base for all persisted entities. Audit stamps are filled by the DbContext.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>Entity owned by a business (tenant). Every query is filtered by BusinessId.</summary>
public interface ITenantEntity
{
    Guid BusinessId { get; set; }
}

/// <summary>Entity that is never physically deleted once it influences historical reporting.</summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAtUtc { get; set; }
}

public abstract class TenantEntity : Entity, ITenantEntity
{
    public Guid BusinessId { get; set; }
}
