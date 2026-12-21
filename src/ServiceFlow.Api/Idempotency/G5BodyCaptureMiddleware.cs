using Microsoft.AspNetCore.Http;
using ServiceFlow.Api.Errors;

namespace ServiceFlow.Api.Idempotency;

public sealed class G5BodyCaptureMiddleware
{
    public const string BodyItemKey = "g5.request-body";

    public const int MaximumBodyBytes = 1_048_576;

    private readonly RequestDelegate _next;

    public G5BodyCaptureMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method) ||
            context.Request.Path.StartsWithSegments("/api/v1/attachments") ||
            (context.Request.Path.Value?.StartsWith("/api/v1/auth/", StringComparison.Ordinal) ?? false))
        {
            await _next(context);
            return;
        }

        context.Request.EnableBuffering();

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        var total = 0;

        while (true)
        {
            var read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted);

            if (read == 0)
            {
                break;
            }

            total += read;

            if (total > MaximumBodyBytes)
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                await context.Response.WriteAsJsonAsync(
                    ApiErrorFactory.Custom(
                        "payload_too_large",
                        "The request body exceeds 1 MiB.",
                        context.TraceIdentifier),
                    cancellationToken: context.RequestAborted);
                return;
            }

            buffer.Write(chunk, 0, read);
        }

        context.Items[BodyItemKey] = buffer.ToArray();
        context.Request.Body.Position = 0;

        await _next(context);
    }
}
