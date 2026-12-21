using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using ServiceFlow.Infrastructure.Idempotency;

namespace ServiceFlow.Api.Idempotency;

public static class G5RequestValidation
{
    public static G5CommandRequest Build(
        HttpContext context,
        G5Scope scope,
        string routeTemplate,
        Guid? branchId = null,
        Guid? customerId = null,
        Guid? serviceRequestId = null,
        Guid? workOrderId = null,
        bool allowCustomerMembership = false)
    {
        var userValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(userValue, out var userId))
        {
            throw G5Exception.Unauthorized();
        }

        ValidateEnvelope(context.Request);
        var keyHash = ReadKeyHash(context.Request);
        var canonicalBody = ReadBody(context);

        var endpoint = context.Request.Path.Value ?? string.Empty;

        if (endpoint.Length is < 1 or > 2048)
        {
            throw G5Exception.Validation("The request path is invalid for an idempotent command.");
        }

        var fingerprint = RequestFingerprint.Compute(
            context.Request.Method,
            routeTemplate,
            endpoint,
            canonicalQuery: null,
            Array.Empty<KeyValuePair<string, string>>(),
            canonicalBody);

        return new G5CommandRequest(
            userId,
            scope,
            scope == G5Scope.Branch ? branchId : null,
            endpoint,
            routeTemplate,
            keyHash,
            fingerprint,
            customerId,
            serviceRequestId,
            workOrderId,
            allowCustomerMembership);
    }

    public static void ValidateEnvelope(HttpRequest request)
    {
        ValidateContentType(request);
        ValidateAccept(request);
        ValidateQuery(request);
    }

    private static byte[] ReadKeyHash(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("Idempotency-Key", out var values))
        {
            throw G5Exception.KeyRequired();
        }

        if (values.Count != 1)
        {
            throw G5Exception.KeyInvalid("Exactly one Idempotency-Key header value is allowed.");
        }

        return IdempotencyKey.ComputeHash(values[0]);
    }

    private static byte[] ReadBody(HttpContext context)
    {
        if (context.Items[G5BodyCaptureMiddleware.BodyItemKey] is not byte[] body || body.Length == 0)
        {
            throw G5Exception.Validation("A JSON request body is required.");
        }

        return CanonicalJson.Canonicalize(body);
    }

    private static void ValidateContentType(HttpRequest request)
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType) ||
            !string.Equals(contentType.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            throw G5Exception.UnsupportedMediaType();
        }

        if (contentType.Charset.HasValue &&
            !string.Equals(contentType.Charset.Value, "utf-8", StringComparison.OrdinalIgnoreCase))
        {
            throw G5Exception.UnsupportedMediaType();
        }
    }

    private static void ValidateAccept(HttpRequest request)
    {
        var accept = request.Headers.Accept;

        if (accept.Count == 0)
        {
            return;
        }

        foreach (var value in accept)
        {
            if (!MediaTypeHeaderValue.TryParse(value, out var mediaType) ||
                !string.Equals(mediaType.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase) ||
                (mediaType.Quality is { } quality && quality <= 0))
            {
                throw G5Exception.NotAcceptable();
            }
        }
    }

    private static void ValidateQuery(HttpRequest request)
    {
        if (request.QueryString.HasValue && request.QueryString.Value != "?")
        {
            throw G5Exception.Validation("Query parameters are not allowed for this idempotent command.");
        }
    }

}
