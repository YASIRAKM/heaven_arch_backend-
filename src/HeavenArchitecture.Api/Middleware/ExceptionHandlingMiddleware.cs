using System.Diagnostics;
using System.Text.Json;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HeavenArchitecture.Api.Middleware;

/// <summary>Maps every exception to the standard error envelope with a stable code and a trace id.</summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _log;
    private readonly IHostEnvironment _env;
    private readonly JsonSerializerOptions _json;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> log, IHostEnvironment env, IOptions<JsonOptions> json)
    {
        _next = next;
        _log = log;
        _env = env;
        _json = json.Value.JsonSerializerOptions;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var (status, error) = Map(ex, context);
            if (status >= 500) _log.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            else _log.LogInformation("Request {Method} {Path} failed with {Code}: {Message}", context.Request.Method, context.Request.Path, error.Code, error.Message);

            context.Response.Clear();
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new ApiErrorResponse { Error = error }, _json));
        }
    }

    private (int Status, ApiError Error) Map(Exception ex, HttpContext ctx)
    {
        var traceId = Activity.Current?.Id ?? ctx.TraceIdentifier;
        return ex switch
        {
            ValidationException v => (400, new ApiError { Code = v.Code, Message = v.Message, Fields = v.Fields, TraceId = traceId }),
            FluentValidation.ValidationException fv => (400, new ApiError
            {
                Code = "VALIDATION_ERROR",
                Message = "One or more fields are invalid.",
                Fields = fv.Errors.GroupBy(e => CamelCase(e.PropertyName)).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray()),
                TraceId = traceId
            }),
            NotFoundException nf => (404, new ApiError { Code = nf.Code, Message = nf.Message, TraceId = traceId }),
            ConflictException c => (409, new ApiError { Code = c.Code, Message = c.Message, TraceId = traceId }),
            BusinessRuleException br => (400, new ApiError { Code = br.Code, Message = br.Message, TraceId = traceId }),
            InvalidStateException ise => (409, new ApiError { Code = ise.Code, Message = ise.Message, TraceId = traceId }),
            ProjectClosedException pc => (409, new ApiError { Code = pc.Code, Message = pc.Message, TraceId = traceId }),
            ForbiddenException f => (403, new ApiError { Code = f.Code, Message = f.Message, TraceId = traceId }),
            UnauthenticatedException u => (401, new ApiError { Code = u.Code, Message = u.Message, TraceId = traceId }),
            FileUploadException fu => (400, new ApiError { Code = fu.Code, Message = fu.Message, TraceId = traceId }),
            ProcessingException p => (502, new ApiError { Code = p.Code, Message = p.Message, TraceId = traceId }),
            DomainException d => (400, new ApiError { Code = d.Code, Message = d.Message, TraceId = traceId }),
            DbUpdateConcurrencyException => (409, new ApiError { Code = "CONFLICT", Message = "The record was modified by another request. Reload and try again.", TraceId = traceId }),
            DbUpdateException dbu when IsUniqueViolation(dbu) => (409, new ApiError { Code = "DUPLICATE_RECORD", Message = "A record with the same key already exists.", TraceId = traceId }),
            BadHttpRequestException bad => (bad.StatusCode, new ApiError { Code = bad.StatusCode == 413 ? "FILE_UPLOAD_FAILED" : "VALIDATION_ERROR", Message = bad.Message, TraceId = traceId }),
            OperationCanceledException => (499, new ApiError { Code = "REQUEST_CANCELLED", Message = "The request was cancelled.", TraceId = traceId }),
            _ => (500, new ApiError
            {
                Code = "INTERNAL_ERROR",
                Message = _env.IsDevelopment() ? ex.Message : "An unexpected error occurred.",
                TraceId = traceId
            })
        };
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException?.Message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase) == true
           || ex.InnerException?.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase) == true;

    public static string CamelCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        // "Lines[0].Quantity" -> "lines[0].quantity"
        var parts = name.Split('.');
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].Length > 0) parts[i] = char.ToLowerInvariant(parts[i][0]) + parts[i][1..];
        return string.Join('.', parts);
    }
}
