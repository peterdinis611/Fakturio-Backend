using Microsoft.AspNetCore.Mvc;

namespace Fakturio.Api.Common;

/// <summary>
/// Unified problem envelope for API errors and FluentValidation failures.
/// FE reads <see cref="Code"/> and <see cref="Errors"/> (camelCase JSON).
/// </summary>
public sealed class ApiProblemDetails : ProblemDetails
{
    public string? Code { get; set; }

    /// <summary>Field-level validation messages (property → messages).</summary>
    public IDictionary<string, string[]>? Errors { get; set; }

    public static ApiProblemDetails From(
        int statusCode,
        string detail,
        string? code = null,
        string? instance = null)
    {
        return new ApiProblemDetails
        {
            Status = statusCode,
            Title = TitleFor(statusCode),
            Detail = detail,
            Code = code,
            Instance = instance,
            Type = $"https://httpstatuses.com/{statusCode}"
        };
    }

    public static ApiProblemDetails Validation(
        IDictionary<string, string[]> errors,
        string? instance = null)
    {
        return new ApiProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Neplatné údaje",
            Detail = "Oprav vyznačené polia a skús znova.",
            Code = ErrorCodes.Validation,
            Errors = errors,
            Instance = instance,
            Type = $"https://httpstatuses.com/{StatusCodes.Status400BadRequest}"
        };
    }

    public static ApiProblemDetails FromModelState(
        Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelState,
        string? instance = null)
    {
        var errors = modelState
            .Where(kv => kv.Value is { Errors.Count: > 0 })
            .ToDictionary(
                kv => string.IsNullOrWhiteSpace(kv.Key) ? "_" : kv.Key,
                kv => kv.Value!.Errors
                    .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage)
                        ? "Neplatná hodnota."
                        : e.ErrorMessage)
                    .Distinct()
                    .ToArray());

        return Validation(errors, instance);
    }

    private static string TitleFor(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "Neplatná požiadavka",
        StatusCodes.Status404NotFound => "Nenájdené",
        StatusCodes.Status409Conflict => "Konflikt",
        StatusCodes.Status422UnprocessableEntity => "Nespracovateľné údaje",
        _ => "Chyba"
    };
}
