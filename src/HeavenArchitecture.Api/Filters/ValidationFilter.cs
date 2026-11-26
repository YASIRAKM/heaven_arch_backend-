using FluentValidation;
using HeavenArchitecture.Api.Middleware;
using HeavenArchitecture.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HeavenArchitecture.Api.Filters;

/// <summary>
/// Runs model-binding errors and FluentValidation validators for every action argument and returns the
/// standard VALIDATION_ERROR envelope instead of ASP.NET's ProblemDetails.
/// </summary>
public sealed class ValidationFilter : IAsyncActionFilter
{
    private readonly IServiceProvider _services;

    public ValidationFilter(IServiceProvider services) => _services = services;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var fields = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        if (!context.ModelState.IsValid)
        {
            foreach (var (key, state) in context.ModelState)
            {
                if (state.Errors.Count == 0) continue;
                var name = ExceptionHandlingMiddleware.CamelCase(string.IsNullOrEmpty(key) ? "body" : key.TrimStart('$', '.'));
                fields[name] = state.Errors.Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? "Invalid value." : e.ErrorMessage).ToList();
            }
        }

        foreach (var (_, value) in context.ActionArguments)
        {
            if (value is null) continue;
            var validatorType = typeof(IValidator<>).MakeGenericType(value.GetType());
            if (_services.GetService(validatorType) is not IValidator validator) continue;

            var result = await validator.ValidateAsync(new ValidationContext<object>(value), context.HttpContext.RequestAborted);
            foreach (var error in result.Errors)
            {
                var name = ExceptionHandlingMiddleware.CamelCase(error.PropertyName);
                if (!fields.TryGetValue(name, out var list)) fields[name] = list = new List<string>();
                if (!list.Contains(error.ErrorMessage)) list.Add(error.ErrorMessage);
            }
        }

        if (fields.Count > 0)
        {
            context.Result = new ObjectResult(new ApiErrorResponse
            {
                Error = new ApiError
                {
                    Code = "VALIDATION_ERROR",
                    Message = "One or more fields are invalid.",
                    Fields = fields.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()),
                    TraceId = System.Diagnostics.Activity.Current?.Id ?? context.HttpContext.TraceIdentifier
                }
            })
            { StatusCode = StatusCodes.Status400BadRequest };
            return;
        }

        await next();
    }
}
