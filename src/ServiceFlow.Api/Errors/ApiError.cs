namespace ServiceFlow.Api.Errors;

public sealed record ApiError(
    string Code,
    string Message,
    string? TraceId = null,
    IReadOnlyDictionary<string, string[]>? Details = null);

public sealed record ApiErrorResponse(ApiError Error);

public static class ApiErrorFactory
{
    public static ApiErrorResponse Internal(string traceId) =>
        new(new ApiError("internal_error", "An unexpected error occurred.", traceId));

    public static ApiErrorResponse Validation(
        string message,
        string traceId,
        IReadOnlyDictionary<string, string[]>? details = null) =>
        new(new ApiError("validation_error", message, traceId, details));

    public static ApiErrorResponse Unauthorized(string message, string traceId) =>
        new(new ApiError("unauthorized", message, traceId));

    public static ApiErrorResponse Forbidden(string message, string traceId) =>
        new(new ApiError("forbidden", message, traceId));

    public static ApiErrorResponse Conflict(string message, string traceId) =>
        new(new ApiError("conflict", message, traceId));

    public static ApiErrorResponse NotFound(string message, string traceId) =>
        new(new ApiError("not_found", message, traceId));

    public static ApiErrorResponse TooManyRequests(string traceId) =>
        new(new ApiError("too_many_requests", "Too many requests. Retry later.", traceId));

    public static ApiErrorResponse PreconditionFailed(string message, string traceId) =>
        new(new ApiError("precondition_failed", message, traceId));

    public static ApiErrorResponse Custom(string code, string message, string? traceId = null) =>
        new(new ApiError(code, message, traceId));
}
