using System.Text.Json;
using ServiceFlow.Api.Errors;
using ServiceFlow.Api.Idempotency;
using ServiceFlow.Application.Equipment;
using ServiceFlow.Application.Equipment.Contracts;
using ServiceFlow.Infrastructure.Idempotency;

namespace ServiceFlow.Api.Equipment;

public static class EquipmentEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapEquipmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/equipment").RequireAuthorization();

        group.AddEndpointFilter(async (context, next) =>
        {
            if (!HttpMethods.IsGet(context.HttpContext.Request.Method) &&
                !context.HttpContext.User.IsInRole("Administrator"))
            {
                return Results.Json(
                    ApiErrorFactory.Custom(
                        "role_forbidden",
                        "Only an Administrator may change the equipment catalog.",
                        context.HttpContext.TraceIdentifier),
                    statusCode: StatusCodes.Status403Forbidden);
            }

            return await next(context);
        });

        group.MapPost("/categories", async (
            HttpContext httpContext,
            CreateEquipmentCategoryRequest request,
            EquipmentCatalogService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var command = G5RequestValidation.Build(
                    httpContext,
                    G5Scope.Global,
                    "/api/v1/equipment/categories");

                var response = await idempotency.ExecuteAsync(
                    command,
                    async token =>
                    {
                        var category = await service.CreateCategoryForIdempotentCommandAsync(request, token);
                        return G5CommandOutcome.Created(
                            JsonSerializer.SerializeToUtf8Bytes(category, JsonOptions),
                            category.Id,
                            "equipment_category",
                            $"/api/v1/equipment/categories/{category.Id}");
                    },
                    cancellationToken);

                return new G5HttpResult(response);
            }
            catch (G5Exception exception)
            {
                return G5ErrorResult.From(httpContext, exception);
            }
        }).WithMetadata(G5EndpointMetadata.Instance);

        group.MapPost("/models", async (
            HttpContext httpContext,
            CreateEquipmentModelRequest request,
            EquipmentCatalogService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var command = G5RequestValidation.Build(
                    httpContext,
                    G5Scope.Global,
                    "/api/v1/equipment/models");

                var response = await idempotency.ExecuteAsync(
                    command,
                    async token =>
                    {
                        var model = await service.CreateModelForIdempotentCommandAsync(request, token);
                        return G5CommandOutcome.Created(
                            JsonSerializer.SerializeToUtf8Bytes(model, JsonOptions),
                            model.Id,
                            "equipment_model",
                            $"/api/v1/equipment/models/{model.Id}");
                    },
                    cancellationToken);

                return new G5HttpResult(response);
            }
            catch (G5Exception exception)
            {
                return G5ErrorResult.From(httpContext, exception);
            }
        }).WithMetadata(G5EndpointMetadata.Instance);

        group.MapGet("/categories", async (
            bool? includeInactive,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var categories = await service.GetCategoriesAsync(
                includeInactive ?? false,
                cancellationToken);

            return Results.Ok(categories);
        });

        group.MapGet("/categories/{id:guid}", async (
            Guid id,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var category = await service.GetCategoryAsync(id, cancellationToken);
            return Results.Ok(category);
        });

        group.MapPut("/categories/{id:guid}", async (
            Guid id,
            UpdateEquipmentCategoryRequest request,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var category = await service.UpdateCategoryAsync(id, request, cancellationToken);
            return Results.Ok(category);
        });

        group.MapPost("/categories/{id:guid}/deactivate", async (
            Guid id,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var category = await service.DeactivateCategoryAsync(id, cancellationToken);
            return Results.Ok(category);
        });

        group.MapPost("/categories/{id:guid}/reactivate", async (
            Guid id,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var category = await service.ReactivateCategoryAsync(id, cancellationToken);
            return Results.Ok(category);
        });

        group.MapGet("/models", async (
            Guid? categoryId,
            bool? includeInactive,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var models = await service.GetModelsAsync(
                categoryId,
                includeInactive ?? false,
                cancellationToken);

            return Results.Ok(models);
        });

        group.MapGet("/models/{id:guid}", async (
            Guid id,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var model = await service.GetModelAsync(id, cancellationToken);
            return Results.Ok(model);
        });

        group.MapPut("/models/{id:guid}", async (
            Guid id,
            UpdateEquipmentModelRequest request,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var model = await service.UpdateModelAsync(id, request, cancellationToken);
            return Results.Ok(model);
        });

        group.MapPost("/models/{id:guid}/deactivate", async (
            Guid id,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var model = await service.DeactivateModelAsync(id, cancellationToken);
            return Results.Ok(model);
        });

        group.MapPost("/models/{id:guid}/reactivate", async (
            Guid id,
            EquipmentCatalogService service,
            CancellationToken cancellationToken) =>
        {
            var model = await service.ReactivateModelAsync(id, cancellationToken);
            return Results.Ok(model);
        });

        return app;
    }
}
