using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ServiceFlow.Application.Equipment;
using ServiceFlow.Application.Operations;

namespace ServiceFlow.Api.Errors;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Unhandled exception for request {TraceId}: {ExceptionType}: {Detail}",
                context.TraceIdentifier,
                exception.GetType().Name,
                PiiMasker.MaskText(exception.ToString()));

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.ContentType = "application/json";

            switch (exception)
            {
                case EquipmentException equipmentException:
                    context.Response.StatusCode = equipmentException.Code switch
                    {
                        EquipmentErrorCode.NotFound => StatusCodes.Status404NotFound,
                        EquipmentErrorCode.Validation => StatusCodes.Status400BadRequest,
                        EquipmentErrorCode.Precondition => StatusCodes.Status409Conflict,
                        EquipmentErrorCode.Conflict => StatusCodes.Status409Conflict,
                        _ => StatusCodes.Status500InternalServerError
                    };

                    var equipmentError = equipmentException.Code switch
                    {
                        EquipmentErrorCode.NotFound => ApiErrorFactory.NotFound(
                            equipmentException.Message,
                            context.TraceIdentifier),
                        EquipmentErrorCode.Validation => ApiErrorFactory.Validation(
                            equipmentException.Message,
                            context.TraceIdentifier),
                        EquipmentErrorCode.Precondition => ApiErrorFactory.PreconditionFailed(
                            equipmentException.Message,
                            context.TraceIdentifier),
                        EquipmentErrorCode.Conflict => ApiErrorFactory.Conflict(
                            equipmentException.Message,
                            context.TraceIdentifier),
                        _ => ApiErrorFactory.Internal(context.TraceIdentifier)
                    };

                    await context.Response.WriteAsJsonAsync(equipmentError);
                    return;
                case AttachmentException attachmentException:
                    context.Response.StatusCode = attachmentException.Code switch
                    {
                        AttachmentErrorCode.Validation => StatusCodes.Status400BadRequest,
                        AttachmentErrorCode.TooLarge => StatusCodes.Status413PayloadTooLarge,
                        AttachmentErrorCode.UnsupportedMediaType => StatusCodes.Status415UnsupportedMediaType,
                        _ => StatusCodes.Status400BadRequest
                    };
                    var attachmentError = attachmentException.Code switch
                    {
                        AttachmentErrorCode.Validation => ApiErrorFactory.Validation(
                            attachmentException.Message,
                            context.TraceIdentifier),
                        AttachmentErrorCode.TooLarge => ApiErrorFactory.Custom(
                            "payload_too_large",
                            attachmentException.Message,
                            context.TraceIdentifier),
                        AttachmentErrorCode.UnsupportedMediaType => ApiErrorFactory.Custom(
                            "unsupported_media_type",
                            attachmentException.Message,
                            context.TraceIdentifier),
                        _ => ApiErrorFactory.Validation(attachmentException.Message, context.TraceIdentifier)
                    };
                    await context.Response.WriteAsJsonAsync(attachmentError);
                    return;
                case ForbiddenOperationException forbiddenException:
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(
                        ApiErrorFactory.Forbidden(forbiddenException.Message, context.TraceIdentifier));
                    return;
                case KeyNotFoundException notFoundException:
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    await context.Response.WriteAsJsonAsync(
                        ApiErrorFactory.NotFound(notFoundException.Message, context.TraceIdentifier));
                    return;
                case DbUpdateException dbUpdateException when FindPostgresException(dbUpdateException)?.SqlState == "23P01":
                    context.Response.StatusCode = StatusCodes.Status409Conflict;
                    await context.Response.WriteAsJsonAsync(
                        ApiErrorFactory.Conflict(
                            "The operation conflicts with an existing appointment slot (XA-08).",
                            context.TraceIdentifier));
                    return;
                case InvalidOperationException conflictException:
                    context.Response.StatusCode = StatusCodes.Status409Conflict;
                    await context.Response.WriteAsJsonAsync(
                        ApiErrorFactory.Conflict(conflictException.Message, context.TraceIdentifier));
                    return;
                case UnauthorizedAccessException:
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(
                        ApiErrorFactory.Unauthorized("Authentication is required.", context.TraceIdentifier));
                    return;
                case ArgumentException argumentException:
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsJsonAsync(
                        ApiErrorFactory.Validation(argumentException.Message, context.TraceIdentifier));
                    return;
                default:
                    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                    await context.Response.WriteAsJsonAsync(
                        ApiErrorFactory.Internal(context.TraceIdentifier));
                    return;
            }
        }
    }

    private static PostgresException? FindPostgresException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgresException)
            {
                return postgresException;
            }
        }

        return null;
    }
}
