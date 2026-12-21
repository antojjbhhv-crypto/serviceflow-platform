namespace ServiceFlow.Infrastructure.Idempotency;

public sealed class G5Exception : Exception
{
    public G5Exception(int statusCode, string code, string message, int? retryAfterSeconds = null)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
        RetryAfterSeconds = retryAfterSeconds;
    }

    public int StatusCode { get; }

    public string Code { get; }

    public int? RetryAfterSeconds { get; }

    public static G5Exception KeyRequired() =>
        new(400, "idempotency_key_required", "The Idempotency-Key header is required.");

    public static G5Exception KeyInvalid(string message) =>
        new(400, "idempotency_key_invalid", message);

    public static G5Exception Validation(string message) =>
        new(400, "validation_error", message);

    public static G5Exception UnsupportedMediaType() =>
        new(415, "unsupported_media_type", "Content-Type must be application/json;charset=utf-8.");

    public static G5Exception NotAcceptable() =>
        new(406, "not_acceptable", "Only application/json is supported.");

    public static G5Exception PayloadTooLarge() =>
        new(413, "payload_too_large", "The request body exceeds 1 MiB.");

    public static G5Exception Unauthorized() =>
        new(401, "unauthorized", "Authentication is required.");

    public static G5Exception RoleForbidden() =>
        new(403, "role_forbidden", "The authenticated user does not hold the required role.");

    public static G5Exception BranchAccessDenied() =>
        new(403, "branch_access_denied", "The authenticated user has no active access to the target branch.");

    public static G5Exception CustomerAccessDenied() =>
        new(403, "customer_access_denied", "The authenticated user is not linked to the target customer.");

    public static G5Exception NotFound(string message) =>
        new(404, "not_found", message);

    public static G5Exception BranchInactive() =>
        new(409, "branch_inactive", "The target branch is inactive.");

    public static G5Exception KeyConflict() =>
        new(409, "idempotency_key_conflict", "The Idempotency-Key was already used with a different request fingerprint.");

    public static G5Exception KeyBusy() =>
        new(503, "idempotency_key_busy", "A request with the same idempotency key is in progress.", 1);

    public static G5Exception ConcurrentUpdate() =>
        new(503, "concurrent_update", "A concurrent update prevented the request from acquiring its locks.", 1);

    public static G5Exception Internal(string message) =>
        new(500, "internal_error", message);
}
