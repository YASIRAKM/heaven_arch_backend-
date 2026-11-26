using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HeavenArchitecture.Api.Filters;

/// <summary>
/// Honors an optional <c>Idempotency-Key</c> header. A replay with the same key and body returns the stored
/// response; the same key with a different body is rejected with 409. Keys are scoped to the business.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotentAttribute : Attribute, IFilterFactory
{
    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<IdempotencyFilter>(services);
}

public sealed class IdempotencyFilter : IAsyncActionFilter
{
    public const string HeaderName = "Idempotency-Key";
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private readonly JsonSerializerOptions _json;

    public IdempotencyFilter(IAppDbContext db, ICurrentUser user, IClock clock, IOptions<JsonOptions> json)
    {
        _db = db;
        _user = user;
        _clock = clock;
        _json = json.Value.JsonSerializerOptions;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var key = context.HttpContext.Request.Headers[HeaderName].ToString().Trim();
        if (string.IsNullOrEmpty(key) || _user.BusinessId is null)
        {
            await next();
            return;
        }
        if (key.Length > 200)
        {
            context.Result = Error(400, "VALIDATION_ERROR", "Idempotency-Key must be at most 200 characters.", context);
            return;
        }

        var route = $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}";
        var hash = Hash(route, context.ActionArguments);
        var businessId = _user.BusinessId.Value;

        var existing = await _db.IdempotencyRecords.FirstOrDefaultAsync(r => r.BusinessId == businessId && r.Key == key, context.HttpContext.RequestAborted);
        if (existing is not null)
        {
            if (existing.RequestHash != hash)
            {
                context.Result = Error(409, "IDEMPOTENCY_CONFLICT", "This Idempotency-Key was already used with a different request.", context);
                return;
            }
            context.HttpContext.Response.Headers["Idempotent-Replayed"] = "true";
            context.Result = new ContentResult { Content = existing.ResponseBody, ContentType = "application/json", StatusCode = existing.StatusCode };
            return;
        }

        var executed = await next();
        if (executed.Exception is not null && !executed.ExceptionHandled) return;
        if (executed.Result is not ObjectResult { Value: not null } result) return;
        var status = result.StatusCode ?? 200;
        if (status is < 200 or >= 300) return;

        _db.IdempotencyRecords.Add(new IdempotencyRecord
        {
            BusinessId = businessId,
            Key = key,
            Route = route,
            RequestHash = hash,
            StatusCode = status,
            ResponseBody = JsonSerializer.Serialize(result.Value, result.Value.GetType(), _json),
            ExpiresAtUtc = _clock.UtcNow.Add(Retention)
        });
        try
        {
            await _db.SaveChangesAsync(context.HttpContext.RequestAborted);
        }
        catch (DbUpdateException)
        {
            // A concurrent request with the same key already stored its response; the client gets this one.
        }
    }

    private string Hash(string route, IDictionary<string, object?> arguments)
    {
        // Only request data participates in the hash; framework values such as CancellationToken are skipped.
        var payload = JsonSerializer.Serialize(
            arguments.Where(kv => kv.Value is not CancellationToken)
                     .OrderBy(kv => kv.Key)
                     .ToDictionary(kv => kv.Key, kv => kv.Value), _json);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(route + "\n" + payload))).ToLowerInvariant();
    }

    private static ObjectResult Error(int status, string code, string message, ActionExecutingContext context)
        => new(new ApiErrorResponse { Error = new ApiError { Code = code, Message = message, TraceId = context.HttpContext.TraceIdentifier } }) { StatusCode = status };
}
