using HeavenArchitecture.Domain.Exceptions;

namespace HeavenArchitecture.Application.Common;

public readonly record struct DateRange(DateOnly From, DateOnly To)
{
    public static DateRange Resolve(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var resolvedTo = to ?? today;
        var resolvedFrom = from ?? new DateOnly(resolvedTo.Year, resolvedTo.Month, 1);
        if (resolvedFrom > resolvedTo)
            throw new ValidationException("from", "'from' must be on or before 'to'.");
        if (resolvedTo.DayNumber - resolvedFrom.DayNumber > 366 * 3)
            throw new ValidationException("to", "Date range cannot exceed three years.");
        return new DateRange(resolvedFrom, resolvedTo);
    }

    public bool Contains(DateOnly d) => d >= From && d <= To;
}
