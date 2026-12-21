using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ServiceFlow.Api.Errors;
using ServiceFlow.Api.Idempotency;
using ServiceFlow.Application.Operations;
using ServiceFlow.Application.Operations.Contracts;
using ServiceFlow.Infrastructure.Idempotency;

namespace ServiceFlow.Api.Operations;

public static class OperationsEndpoints
{
    private static readonly string[] StaffRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician",
        "WarehouseManager",
        "Manager"
    };

    private static readonly string[] DispatcherRoles =
    {
        "Administrator",
        "Dispatcher"
    };

    private static readonly string[] RequestRoles =
    {
        "Administrator",
        "Dispatcher",
        "Customer"
    };

    private static readonly string[] WorkOrderReadRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician",
        "WarehouseManager",
        "Manager",
        "Customer"
    };

    private static readonly string[] EstimateReadRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician",
        "Manager",
        "Customer"
    };

    private static readonly string[] EstimateWriteRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician"
    };

    private static readonly string[] EstimateDecisionRoles =
    {
        "Administrator",
        "Customer"
    };

    private static readonly string[] CancellationRoles =
    {
        "Administrator",
        "Dispatcher",
        "Manager"
    };

    private static readonly string[] TechnicianRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician"
    };

    private static readonly string[] RepairTaskComposeRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician"
    };

    private static readonly string[] RepairTaskAssignRoles =
    {
        "Technician"
    };

    private static readonly string[] RepairTaskCancelRoles =
    {
        "Administrator",
        "Dispatcher",
        "Manager"
    };

    private static readonly string[] AttachmentReadRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician",
        "WarehouseManager",
        "Manager",
        "Customer"
    };

    private static readonly string[] AttachmentWriteRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician",
        "Customer"
    };

    public static IEndpointRouteBuilder MapOperationsEndpoints(
        this IEndpointRouteBuilder app,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var group = app.MapGroup("/api/v1");

        group.MapGet("/dashboard", async (
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetDashboardAsync(cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/customers", async (
            string? search,
            int? page,
            int? pageSize,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetCustomersAsync(
                search,
                page ?? 1,
                pageSize ?? 25,
                cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/customers", async (
            HttpContext httpContext,
            CreateCustomerRequest request,
            OperationsService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
            await G5EndpointSupport.ExecuteAsync(
                httpContext,
                idempotency,
                G5Scope.Branch,
                "/api/v1/customers",
                token => service.CreateCustomerAsync(request, token),
                customer => G5CommandOutcome.Created(
                    G5EndpointSupport.Serialize(customer),
                    customer.Id,
                    "customer",
                    $"/api/v1/customers/{customer.Id}")))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles))
            .WithMetadata(G5EndpointMetadata.Instance);

        group.MapGet("/customers/{id:guid}", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetCustomerAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/customers/{id:guid}/contacts", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetContactsAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/customers/{id:guid}/contacts", async (
            Guid id,
            HttpContext httpContext,
            CreateContactRequest request,
            OperationsService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
        {
            if (!environment.IsEnvironment("G5Testing") ||
                !configuration.GetValue<bool>("Features:CustomerContactEndpoint"))
            {
                return Results.NotFound();
            }

            return await G5EndpointSupport.ExecuteAsync(
                httpContext,
                idempotency,
                G5Scope.Branch,
                "/api/v1/customers/{id}/contacts",
                token => service.CreateContactAsync(id, request, token),
                contact => G5CommandOutcome.Created(
                    G5EndpointSupport.Serialize(contact),
                    contact.Id,
                    "customer_contact",
                    $"/api/v1/customers/{id}/contacts/{contact.Id}"),
                customerId: id);
        })
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles))
            .WithMetadata(G5EndpointMetadata.Instance);

        group.MapPut("/customers/{id:guid}", async (
            Guid id,
            UpdateCustomerRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateCustomerAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/customers/{id:guid}/contacts/{contactId:guid}/primary", async (
            Guid id,
            Guid contactId,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.SetPrimaryContactAsync(id, contactId, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/customers/{id:guid}/contacts/{contactId:guid}/deactivate", async (
            Guid id,
            Guid contactId,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.DeactivateContactAsync(id, contactId, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/customers/{id:guid}/deactivate", async (
            Guid id,
            CustomerReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.DeactivateCustomerAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/customers/{id:guid}/reactivate", async (
            Guid id,
            CustomerReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ReactivateCustomerAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/customers/{id:guid}/archive", async (
            Guid id,
            CustomerReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ArchiveCustomerAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole("Administrator"));

        group.MapPost("/customers/{id:guid}/anonymize", async (
            Guid id,
            CustomerReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.AnonymizeCustomerAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole("Administrator"));

        group.MapGet("/assets", async (
            Guid? customerId,
            int? page,
            int? pageSize,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAssetsAsync(
                customerId,
                page ?? 1,
                pageSize ?? 25,
                cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/assets/{id:guid}", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAssetAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPut("/assets/{id:guid}", async (
            Guid id,
            UpdateAssetRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateAssetAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/assets/{id:guid}/out-of-service", async (
            Guid id,
            AssetReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.MarkAssetOutOfServiceAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/assets/{id:guid}/return-to-service", async (
            Guid id,
            AssetReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ReturnAssetToServiceAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/assets/{id:guid}/retire", async (
            Guid id,
            AssetReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.RetireAssetAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/assets/{id:guid}/archive", async (
            Guid id,
            AssetReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ArchiveAssetAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole("Administrator"));

        group.MapPost("/assets", async (
            HttpContext httpContext,
            CreateAssetRequest request,
            OperationsService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
            await G5EndpointSupport.ExecuteAsync(
                httpContext,
                idempotency,
                G5Scope.Branch,
                "/api/v1/assets",
                token => service.CreateAssetAsync(request, token),
                created => G5CommandOutcome.Created(
                    G5EndpointSupport.Serialize(created),
                    created.Id,
                    "asset",
                    $"/api/v1/assets/{created.Id}"),
                customerId: request.CustomerId))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles))
            .WithMetadata(G5EndpointMetadata.Instance);

        group.MapGet("/requests", async (
            string? status,
            string? search,
            int? page,
            int? pageSize,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetServiceRequestsAsync(
                status,
                search,
                page ?? 1,
                pageSize ?? 25,
                cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/requests", async (
            HttpContext httpContext,
            CreateServiceRequestRequest request,
            OperationsService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
            await G5EndpointSupport.ExecuteAsync(
                httpContext,
                idempotency,
                G5Scope.Branch,
                "/api/v1/requests",
                token => service.CreateServiceRequestAsync(request, token),
                created => G5CommandOutcome.Created(
                    G5EndpointSupport.Serialize(created),
                    created.Id,
                    "service_request",
                    $"/api/v1/requests/{created.Id}"),
                customerId: request.CustomerId,
                allowCustomerMembership: true))
            .RequireAuthorization(policy => policy.RequireRole(RequestRoles))
            .WithMetadata(G5EndpointMetadata.Instance);

        group.MapPost("/service-requests", async (
            HttpContext httpContext,
            CreateServiceRequestRequest request,
            OperationsService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
            await G5EndpointSupport.ExecuteAsync(
                httpContext,
                idempotency,
                G5Scope.Branch,
                "/api/v1/service-requests",
                token => service.CreateServiceRequestAsync(request, token),
                created => G5CommandOutcome.Created(
                    G5EndpointSupport.Serialize(created),
                    created.Id,
                    "service_request",
                    $"/api/v1/service-requests/{created.Id}"),
                customerId: request.CustomerId,
                allowCustomerMembership: true))
            .RequireAuthorization(policy => policy.RequireRole(RequestRoles))
            .WithMetadata(G5EndpointMetadata.Instance);

        group.MapPost("/requests/{id:guid}/triage", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.TriageServiceRequestAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/requests/{id:guid}/accept", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.AcceptServiceRequestAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/requests/{id:guid}/reject", async (
            Guid id,
            RejectServiceRequestRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.RejectServiceRequestAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/requests/{id:guid}/start", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.StartServiceRequestAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapPost("/requests/{id:guid}/resolve", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ResolveServiceRequestAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapPost("/requests/{id:guid}/close", async (
            Guid id,
            ServiceRequestReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CloseServiceRequestAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/requests/{id:guid}/reopen", async (
            Guid id,
            ServiceRequestReasonRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ReopenServiceRequestAsync(id, request.Reason, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapGet("/technicians", async (
            Guid? branchId,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetTechniciansAsync(branchId, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/work-orders", async (
            string? status,
            int? page,
            int? pageSize,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetWorkOrdersAsync(
                status,
                page ?? 1,
                pageSize ?? 25,
                cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/work-orders", async (
            HttpContext httpContext,
            CreateWorkOrderRequest request,
            OperationsService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
            await G5EndpointSupport.ExecuteAsync(
                httpContext,
                idempotency,
                G5Scope.Branch,
                "/api/v1/work-orders",
                token => service.CreateWorkOrderAsync(request, token),
                created => G5CommandOutcome.Created(
                    G5EndpointSupport.Serialize(created),
                    created.Id,
                    "work_order",
                    $"/api/v1/work-orders/{created.Id}"),
                serviceRequestId: request.ServiceRequestId))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles))
            .WithMetadata(G5EndpointMetadata.Instance);

        group.MapPost("/work-orders/{id:guid}/diagnosis/start", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.StartDiagnosisAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapPost("/work-orders/{id:guid}/diagnosis", async (
            Guid id,
            DiagnosisRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CompleteDiagnosisAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapGet("/appointments", async (
            Guid? workOrderId,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAppointmentsAsync(workOrderId, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/appointments/{id:guid}", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAppointmentAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/work-orders/{id:guid}/appointments", async (
            Guid id,
            CreateAppointmentRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Created(
                $"/api/v1/work-orders/{id}/appointments",
                await service.CreateAppointmentAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPut("/appointments/{id:guid}", async (
            Guid id,
            RescheduleAppointmentRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.RescheduleAppointmentAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/appointments/{id:guid}/cancel", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CancelAppointmentAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapGet("/work-orders/{id:guid}/work-logs", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetWorkLogsAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/work-logs/{id:guid}", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetWorkLogAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/work-orders/{id:guid}/work-logs/start", async (
            Guid id,
            StartWorkLogRequest? request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Created(
                $"/api/v1/work-orders/{id}/work-logs",
                await service.StartWorkLogAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapPost("/work-orders/{id:guid}/work-logs/stop", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.StopWorkLogAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapGet("/work-orders/{id:guid}/repair-tasks", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetRepairTasksAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/repair-tasks/{id:guid}", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetRepairTaskAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/work-orders/{id:guid}/repair-tasks", async (
            HttpContext httpContext,
            Guid id,
            AddRepairTaskRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            var repairTaskKey = ReadRepairTaskKey(httpContext);
            var result = await service.AddRepairTaskWithReplayAsync(id, request, repairTaskKey, cancellationToken);
            return result.Replayed
                ? Results.Ok(result.Task)
                : Results.Created($"/api/v1/repair-tasks/{result.Task.Id}", result.Task);
        })
            .RequireAuthorization(policy => policy.RequireRole(RepairTaskComposeRoles));

        group.MapPut("/repair-tasks/{id:guid}", async (
            Guid id,
            UpdateRepairTaskRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.UpdateRepairTaskAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(RepairTaskComposeRoles));

        group.MapPost("/repair-tasks/{id:guid}/start", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.StartRepairTaskAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(RepairTaskAssignRoles));

        group.MapPost("/repair-tasks/{id:guid}/complete", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CompleteRepairTaskAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(RepairTaskAssignRoles));

        group.MapPost("/repair-tasks/{id:guid}/cancel", async (
            Guid id,
            CancelRepairTaskRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CancelRepairTaskAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(RepairTaskCancelRoles));

        group.MapGet("/notifications", async (
            bool? unreadOnly,
            int? page,
            int? pageSize,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetNotificationsAsync(
                unreadOnly,
                page ?? 1,
                pageSize ?? 25,
                cancellationToken)))
            .RequireAuthorization();

        group.MapPost("/notifications/{id:guid}/read", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.MarkNotificationReadAsync(id, cancellationToken)))
            .RequireAuthorization();

        group.MapGet("/work-orders/{id:guid}/diagnostics", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetDiagnosticsAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/work-orders/{id:guid}/diagnostics", async (
            Guid id,
            AddDiagnosticRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Created(
                $"/api/v1/work-orders/{id}/diagnostics",
                await service.AddDiagnosticAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapGet("/diagnostics/{id:guid}", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetDiagnosticAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/diagnostics/{id:guid}/finalize", async (
            Guid id,
            AddDiagnosticRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.FinalizeDiagnosticAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapPost("/work-orders/{id:guid}/diagnosis/complete", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CompleteDiagnosisFromProtocolAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapGet("/work-orders/{id:guid}/estimates", async (
            Guid id,
            HttpContext httpContext,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            await AuthorizeEstimateReadAsync(httpContext, id, service, cancellationToken);
            return Results.Ok(await service.GetEstimatesAsync(id, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateReadRoles));

        group.MapPost("/work-orders/{id:guid}/estimates", async (
            Guid id,
            HttpContext httpContext,
            CreateEstimateDraftRequest? request,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            EnsureEstimateWriteRole(httpContext);
            return Results.Created(
                $"/api/v1/work-orders/{id}/estimates/latest",
                await service.CreateEstimateDraftAsync(id, request, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateWriteRoles));

        group.MapPut("/estimates/{id:guid}/terms", async (
            Guid id,
            HttpContext httpContext,
            SetEstimateTermsRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            EnsureEstimateWriteRole(httpContext);
            return Results.Ok(await service.SetEstimateTermsAsync(id, request, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateWriteRoles));

        group.MapGet("/work-orders/{id:guid}/estimates/latest", async (
            Guid id,
            HttpContext httpContext,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            await AuthorizeEstimateReadAsync(httpContext, id, service, cancellationToken);
            return Results.Ok(await service.GetLatestEstimateAsync(id, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateReadRoles));

        group.MapGet("/estimates/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            var estimate = await service.GetEstimateAsync(id, cancellationToken);
            await AuthorizeEstimateReadAsync(httpContext, estimate.WorkOrderId, service, cancellationToken);
            return Results.Ok(estimate);
        }).RequireAuthorization(policy => policy.RequireRole(EstimateReadRoles));

        group.MapPost("/estimates/{id:guid}/items", async (
            Guid id,
            HttpContext httpContext,
            AddEstimateItemRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            EnsureEstimateWriteRole(httpContext);
            return Results.Ok(await service.AddEstimateItemAsync(id, request, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateWriteRoles));

        group.MapDelete("/estimates/{id:guid}/items/{itemId:guid}", async (
            Guid id,
            Guid itemId,
            HttpContext httpContext,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            EnsureEstimateWriteRole(httpContext);
            return Results.Ok(await service.RemoveEstimateItemAsync(id, itemId, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateWriteRoles));

        group.MapPost("/estimates/{id:guid}/submit", async (
            Guid id,
            HttpContext httpContext,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            EnsureEstimateWriteRole(httpContext);
            return Results.Ok(await service.SubmitEstimateAsync(id, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateWriteRoles));

        group.MapPost("/estimates/{id:guid}/approve", async (
            Guid id,
            HttpContext httpContext,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            await EnsureEstimateDecisionActorAsync(httpContext, id, service, cancellationToken);
            return Results.Ok(await service.ApproveEstimateVersionAsync(id, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateDecisionRoles));

        group.MapPost("/estimates/{id:guid}/reject", async (
            Guid id,
            HttpContext httpContext,
            RejectEstimateVersionRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            await EnsureEstimateDecisionActorAsync(httpContext, id, service, cancellationToken);
            return Results.Ok(await service.RejectEstimateVersionAsync(id, request, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateDecisionRoles));

        group.MapPost("/estimates/{id:guid}/decline", async (
            Guid id,
            HttpContext httpContext,
            DeclineRepairRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            await EnsureEstimateDecisionActorAsync(httpContext, id, service, cancellationToken);
            return Results.Ok(await service.DeclineRepairAsync(id, request, cancellationToken));
        }).RequireAuthorization(policy => policy.RequireRole(EstimateDecisionRoles));

        group.MapPost("/work-orders/{id:guid}/estimate/approve", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ApproveEstimateAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/work-orders/{id:guid}/estimate/reject", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.RejectEstimateAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/work-orders/{id:guid}/schedule/appointment", async (
            Guid id,
            ScheduleWorkFromAppointmentRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ScheduleWorkFromAppointmentAsync(id, request.ScheduledAt, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/work-orders/{id:guid}/schedule", async (
            Guid id,
            ScheduleWorkOrderRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ScheduleWorkOrderAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/work-orders/{id:guid}/start", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.StartWorkOrderAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapPost("/work-orders/{id:guid}/complete", async (
            Guid id,
            CompleteWorkOrderRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CompleteWorkOrderAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(TechnicianRoles));

        group.MapPost("/work-orders/{id:guid}/quality/pass", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.PassQualityAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/work-orders/{id:guid}/quality/fail", async (
            Guid id,
            FailQualityRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.FailQualityAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/work-orders/{id:guid}/deliver", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.DeliverAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(DispatcherRoles));

        group.MapPost("/work-orders/{id:guid}/cancel", async (
            Guid id,
            CancelWorkOrderRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.CancelWorkOrderAsync(id, request, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(CancellationRoles));

        group.MapGet("/parts", async (
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetPartsAsync(cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/parts", async (
            HttpContext httpContext,
            CreatePartRequest request,
            OperationsService service,
            G5IdempotencyService idempotency,
            CancellationToken cancellationToken) =>
            await G5EndpointSupport.ExecuteAsync(
                httpContext,
                idempotency,
                G5Scope.Global,
                "/api/v1/parts",
                token => service.CreatePartAsync(request, token),
                part => G5CommandOutcome.Created(
                    G5EndpointSupport.Serialize(part),
                    part.Id,
                    "part",
                    $"/api/v1/parts/{part.Id}")))
            .RequireAuthorization(policy => policy.RequireRole("Administrator"))
            .WithMetadata(G5EndpointMetadata.Instance);

        group.MapGet("/reservations", async (
            Guid? workOrderId,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetReservationsAsync(workOrderId, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/work-orders/{id:guid}/reservations", async (
            Guid id,
            ReservePartRequest request,
            OperationsService service,
            CancellationToken cancellationToken) =>
        {
            var reservation = await service.ReservePartAsync(id, request, cancellationToken);
            return Results.Created($"/api/v1/reservations/{reservation.Id}", reservation);
        }).RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapPost("/reservations/{id:guid}/release", async (
            Guid id,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.ReleaseReservationAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(StaffRoles));

        group.MapGet("/audit", async (
            int? page,
            int? pageSize,
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAuditLogsAsync(
                page ?? 1,
                pageSize ?? 50,
                cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole("Administrator", "Manager"));

        group.MapPost("/audit/retention/purge", async (
            OperationsService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.PurgeExpiredAuditLogsAsync(cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole("Administrator"));

        group.MapGet("/attachments", async (
            string? entityType,
            Guid? entityId,
            AttachmentService service,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(entityType) || entityId is null)
            {
                throw AttachmentException.Validation(
                    "entityType and entityId query parameters are required.");
            }

            return Results.Ok(await service.GetAttachmentsAsync(
                entityType,
                entityId.Value,
                cancellationToken));
        })
            .RequireAuthorization(policy => policy.RequireRole(AttachmentReadRoles));

        group.MapPost("/attachments", async (
            HttpContext httpContext,
            AttachmentService service,
            CancellationToken cancellationToken) =>
        {
            if (!httpContext.Request.HasFormContentType)
            {
                throw AttachmentException.Validation("Multipart form data is required.");
            }

            IFormCollection form;
            try
            {
                form = await httpContext.Request.ReadFormAsync(cancellationToken);
            }
            catch (InvalidDataException)
            {
                throw AttachmentException.TooLarge("Attachment exceeds the 10 MB limit.");
            }

            var entityType = form["entityType"].ToString();
            if (!Guid.TryParse(form["entityId"].ToString(), out var entityId))
            {
                throw AttachmentException.Validation("A valid entityId form field is required.");
            }

            var file = form.Files.GetFile("file")
                ?? throw AttachmentException.Validation("A file form field is required.");

            await using var stream = file.OpenReadStream();
            var created = await service.UploadAsync(
                entityType,
                entityId,
                file.FileName,
                file.ContentType,
                stream,
                cancellationToken);
            return Results.Created($"/api/v1/attachments/{created.Id}", created);
        })
            .RequireAuthorization(policy => policy.RequireRole(AttachmentWriteRoles));

        group.MapGet("/attachments/{id:guid}", async (
            Guid id,
            AttachmentService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAsync(id, cancellationToken)))
            .RequireAuthorization(policy => policy.RequireRole(AttachmentReadRoles));

        group.MapGet("/attachments/{id:guid}/content", async (
            Guid id,
            HttpContext httpContext,
            AttachmentService service,
            CancellationToken cancellationToken) =>
        {
            var download = await service.DownloadAsync(id, cancellationToken);
            httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(
                download.Content,
                download.Metadata.ContentType,
                download.Metadata.FileName,
                enableRangeProcessing: false);
        })
            .RequireAuthorization(policy => policy.RequireRole(AttachmentReadRoles));

        group.MapDelete("/attachments/{id:guid}", async (
            Guid id,
            AttachmentService service,
            CancellationToken cancellationToken) =>
        {
            await service.DeleteAsync(id, cancellationToken);
            return Results.NoContent();
        })
            .RequireAuthorization(policy => policy.RequireRole(AttachmentWriteRoles));

        return app;
    }

    private static string? ReadRepairTaskKey(HttpContext httpContext)
    {
        if (!httpContext.Request.Headers.TryGetValue("RepairTask-Key", out var values))
        {
            return null;
        }

        if (values.Count != 1)
        {
            throw new ArgumentException("Exactly one RepairTask-Key header value is allowed.");
        }

        return values[0];
    }

    private static void EnsureEstimateWriteRole(HttpContext httpContext)
    {
        var user = httpContext.User;

        if (!user.IsInRole("Administrator") && !user.IsInRole("Dispatcher") && !user.IsInRole("Technician"))
        {
            throw new ForbiddenOperationException("Role may not modify estimates.");
        }
    }

    private static Task EnsureEstimateDecisionActorAsync(
        HttpContext httpContext,
        Guid estimateId,
        OperationsService service,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;

    private static Task AuthorizeEstimateReadAsync(
        HttpContext httpContext,
        Guid workOrderId,
        OperationsService service,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
