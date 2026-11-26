using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace HeavenArchitecture.Infrastructure.Persistence;

/// <summary>
/// Oracle's MySql.Data driver returns DATE columns as DateTime and cannot cast them to DateOnly,
/// so every DateOnly is mapped through DateTime explicitly. The column type stays `date`.
/// </summary>
public sealed class DateOnlyToDateTimeConverter : ValueConverter<DateOnly, DateTime>
{
    public DateOnlyToDateTimeConverter()
        : base(d => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), dt => DateOnly.FromDateTime(dt)) { }
}

/// <summary>
/// Stored UTC timestamps come back as DateTimeKind.Unspecified from MySQL; mark them as UTC on read
/// so JSON serialization emits the trailing "Z".
/// </summary>
public sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(), v => DateTime.SpecifyKind(v, DateTimeKind.Utc)) { }
}
