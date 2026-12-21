using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ServiceFlow.Api.Errors;
using ServiceFlow.Infrastructure.Idempotency;

namespace ServiceFlow.Api.Idempotency;

public static class G5EndpointSupport
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<IResult> ExecuteAsync<T>(
        HttpContext httpContext,
        G5IdempotencyService idempotency,
        G5Scope scope,
        string routeTemplate,
        Func<CancellationToken, Task<T>> command,
        Func<T, G5CommandOutcome> outcome,
        Guid? branchId = null,
        Guid? customerId = null,
        Guid? serviceRequestId = null,
        Guid? workOrderId = null,
        bool allowCustomerMembership = false)
    {
        try
        {
            var request = G5RequestValidation.Build(
                httpContext,
                scope,
                routeTemplate,
                branchId,
                customerId,
                serviceRequestId,
                workOrderId,
                allowCustomerMembership);

            var response = await idempotency.ExecuteAsync(
                request,
                async cancellationToken => outcome(await command(cancellationToken)),
                httpContext.RequestAborted);

            return new G5HttpResult(response);
        }
        catch (G5Exception exception)
        {
            return G5ErrorResult.From(httpContext, exception);
        }
        catch (KeyNotFoundException exception)
        {
            return Results.Json(
                ApiErrorFactory.NotFound(exception.Message, httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status404NotFound);
        }
        catch (InvalidOperationException exception)
        {
            return Results.Json(
                ApiErrorFactory.Conflict(exception.Message, httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (ArgumentException exception)
        {
            return Results.Json(
                ApiErrorFactory.Validation(exception.Message, httpContext.TraceIdentifier),
                statusCode: StatusCodes.Status400BadRequest);
        }
    }

    public static byte[] Serialize<T>(T value) =>
        JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions);
}
