namespace HeavenArchitecture.Application.Common;

/// <summary>Standard success envelope: { "data": ..., "meta": { ... } }.</summary>
public sealed class ApiResponse<T>
{
    public T? Data { get; init; }
    public object Meta { get; init; } = new { };
}

public static class ApiResponse
{
    public static ApiResponse<T> Ok<T>(T data, object? meta = null) => new() { Data = data, Meta = meta ?? new { } };

    public static ApiResponse<IReadOnlyList<T>> Paged<T>(PagedResult<T> page) => new()
    {
        Data = page.Items,
        Meta = new PageMeta(page.Page, page.PageSize, page.TotalCount, page.TotalPages)
    };
}

public sealed record PageMeta(int Page, int PageSize, int TotalCount, int TotalPages);

/// <summary>Standard error envelope: { "error": { code, message, fields, traceId } }.</summary>
public sealed class ApiErrorResponse
{
    public ApiError Error { get; init; } = new();
}

public sealed class ApiError
{
    public string Code { get; init; } = "INTERNAL_ERROR";
    public string Message { get; init; } = "An unexpected error occurred.";
    public IDictionary<string, string[]>? Fields { get; init; }
    public string? TraceId { get; init; }
}
