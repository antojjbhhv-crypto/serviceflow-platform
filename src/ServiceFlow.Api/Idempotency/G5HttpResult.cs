using Microsoft.AspNetCore.Http;
using ServiceFlow.Api.Errors;
using ServiceFlow.Infrastructure.Idempotency;

namespace ServiceFlow.Api.Idempotency;

public sealed class G5HttpResult : IResult
{
    private readonly G5Response _response;

    public G5HttpResult(G5Response response)
    {
        _response = response;
    }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = _response.StatusCode;

        foreach (var header in _response.Headers)
        {
            httpContext.Response.Headers[header.Name] = header.Value;
        }

        if (_response.Replayed)
        {
            httpContext.Response.Headers["Idempotency-Replayed"] = "true";
        }

        httpContext.Response.ContentLength = _response.Body.Length;
        await httpContext.Response.Body.WriteAsync(_response.Body, httpContext.RequestAborted);
    }
}

public static class G5ErrorResult
{
    public static IResult From(HttpContext context, G5Exception exception)
    {
        if (exception.RetryAfterSeconds is { } retryAfter)
        {
            context.Response.Headers.RetryAfter = retryAfter.ToString();
        }

        return Results.Json(
            ApiErrorFactory.Custom(exception.Code, exception.Message, context.TraceIdentifier),
            statusCode: exception.StatusCode);
    }
}
