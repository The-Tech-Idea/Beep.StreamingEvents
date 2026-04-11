using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Services.Facades;

/// <summary>
/// Uniform result returned by every operator facade method,
/// carrying success/failure state, an optional typed value, warnings, and validation issues.
/// </summary>
public sealed record OperatorActionResult<T>
{
    private static readonly IReadOnlyList<string> EmptyWarnings = Array.Empty<string>();
    private static readonly IReadOnlyList<OperatorValidationIssue> EmptyValidationIssues = Array.Empty<OperatorValidationIssue>();

    public bool IsSuccess { get; init; }
    public bool IsNoOp { get; init; }
    public T? Value { get; init; }
    public string Summary { get; init; } = string.Empty;
    public OperatorErrorCategory ErrorCategory { get; init; }
    public string? Detail { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = EmptyWarnings;
    public IReadOnlyList<OperatorValidationIssue> ValidationIssues { get; init; } = EmptyValidationIssues;

    public static OperatorActionResult<T> Success(
        T value,
        string summary,
        IReadOnlyList<string>? warnings = null,
        bool isNoOp = false)
        => new()
        {
            IsSuccess = true,
            IsNoOp = isNoOp,
            Value = value,
            Summary = summary,
            ErrorCategory = OperatorErrorCategory.None,
            Warnings = warnings ?? EmptyWarnings,
            ValidationIssues = EmptyValidationIssues,
        };

    public static OperatorActionResult<T> ValidationFailed(
        string summary,
        params OperatorValidationIssue[] issues)
        => new()
        {
            Summary = summary,
            ErrorCategory = OperatorErrorCategory.Validation,
            ValidationIssues = issues.Length == 0 ? EmptyValidationIssues : issues,
        };

    public static OperatorActionResult<T> Conflict(string summary, string? detail = null)
        => Failure(summary, OperatorErrorCategory.Conflict, detail);

    public static OperatorActionResult<T> NotFound(string summary, string? detail = null)
        => Failure(summary, OperatorErrorCategory.NotFound, detail);

    public static OperatorActionResult<T> Unsupported(string summary, string? detail = null)
        => Failure(summary, OperatorErrorCategory.Unsupported, detail);

    public static OperatorActionResult<T> Cancelled(string summary = "Operation cancelled.", string? detail = null)
        => Failure(summary, OperatorErrorCategory.Cancelled, detail);

    public static OperatorActionResult<T> Unexpected(string summary, string? detail = null)
        => Failure(summary, OperatorErrorCategory.Unexpected, detail);

    public static OperatorActionResult<T> Failure(
        string summary,
        OperatorErrorCategory category,
        string? detail = null,
        IReadOnlyList<string>? warnings = null,
        IReadOnlyList<OperatorValidationIssue>? validationIssues = null)
        => new()
        {
            Summary = summary,
            ErrorCategory = category,
            Detail = detail,
            Warnings = warnings ?? EmptyWarnings,
            ValidationIssues = validationIssues ?? EmptyValidationIssues,
        };
}