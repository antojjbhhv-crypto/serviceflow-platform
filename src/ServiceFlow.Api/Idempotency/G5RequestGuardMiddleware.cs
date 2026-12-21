using Microsoft.AspNetCore.Http;
using ServiceFlow.Infrastructure.Idempotency;

namespace ServiceFlow.Api.Idempotency;

public sealed class G5RequestGuardMiddleware
{
    private readonly RequestDelegate _next;

    public G5RequestGuardMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method) ||
            context.GetEndpoint()?.Metadata.GetMetadata<G5EndpointMetadata>() is null)
        {
            await _next(context);
            return;
        }

        try
        {
            G5RequestValidation.ValidateEnvelope(context.Request);
        }
        catch (G5Exception exception)
        {
            await G5ErrorResult.From(context, exception).ExecuteAsync(context);
            return;
        }

        await _next(context);
    }
}

public sealed class G5EndpointMetadata
{
    public static readonly G5EndpointMetadata Instance = new();

    private G5EndpointMetadata()
    {
    }
}
