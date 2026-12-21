using ServiceFlow.Domain.Operations;

namespace ServiceFlow.Application.Operations.Contracts;

public sealed record CustomerDto(
    Guid Id,
    Guid BranchId,
    string Name,
    string ContactPerson,
    string Phone,
    string Email,
    string Address,
    string Status,
    string Kind,
    DateTimeOffset? ArchivedAt,
    Guid? ArchivedBy,
    string? ArchiveReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AnonymizedAt = null,
    Guid? AnonymizedBy = null);

public sealed record AssetDto(
    Guid Id,
    Guid CustomerId,
    string CustomerName,
    Guid? EquipmentModelId,
    string Name,
    string Manufacturer,
    string ModelName,
    string SerialNumber,
    DateOnly? PurchasedOn,
    DateOnly? WarrantyUntil,
    string Location,
    string Specifications,
    string Status,
    string? InventoryNumber,
    DateTimeOffset? ArchivedAt,
    Guid? ArchivedBy,
    string? ArchiveReason,
    DateTimeOffset CreatedAt);

public sealed record ServiceRequestDto(
    Guid Id,
    string Number,
    Guid CustomerId,
    string CustomerName,
    Guid AssetId,
    string AssetName,
    string Description,
    string Priority,
    string Status,
    Guid CreatedByUserId,
    Guid? DispatcherId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Guid? CustomerContactId,
    DateTimeOffset? ClosedAt,
    string ClosedReason,
    string ReopenedReason);

public sealed record WorkOrderDto(
    Guid Id,
    string Number,
    Guid ServiceRequestId,
    string RequestNumber,
    string CustomerName,
    string AssetName,
    Guid? TechnicianId,
    string TechnicianName,
    string Status,
    DateTimeOffset? ScheduledAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string Diagnosis,
    string RepairResult,
    int WarrantyDays,
    decimal LaborCost,
    decimal PartsCost,
    decimal TotalCost,
    string EstimateDecision,
    string? CancelInitiator,
    string? CancelReasonCode,
    string? CancelReason,
    Guid? CancelledBy,
    DateTimeOffset? CancelledAt,
    DateTimeOffset CreatedAt,
    string ReworkReason);

public sealed record PartDto(
    Guid Id,
    string Sku,
    string Name,
    string Unit,
    decimal UnitPrice,
    bool IsActive);

public sealed record ReservationDto(
    Guid Id,
    Guid WorkOrderId,
    Guid PartId,
    string PartSku,
    string PartName,
    int Quantity,
    string Status,
    string ExternalReservationId,
    string FailureReason,
    DateTimeOffset CreatedAt);

public sealed record TechnicianDto(
    Guid Id,
    string DisplayName,
    Guid? BranchId);

public sealed record AuditLogDto(
    Guid Id,
    Guid? UserId,
    string Action,
    string EntityType,
    Guid EntityId,
    string Details,
    string RequestId,
    DateTimeOffset CreatedAt);

public sealed record DashboardDto(
    int Customers,
    int Assets,
    int OpenRequests,
    int ActiveWorkOrders,
    int CompletedWorkOrders,
    decimal TotalRepairCost);

public sealed record CreateCustomerRequest(
    string Name,
    string ContactPerson,
    string Phone,
    string Email,
    string Address);

public sealed record UpdateCustomerRequest(
    string Name,
    string ContactPerson,
    string Phone,
    string Email,
    string Address,
    Guid? BranchId = null);

public sealed record CreateContactRequest(
    string FullName,
    string Email,
    string Phone,
    string Position,
    bool IsPrimary);

public sealed record CustomerReasonRequest(string Reason);

public sealed record AttachmentDto(
    Guid Id,
    string EntityType,
    Guid EntityId,
    string FileName,
    string ContentType,
    int SizeBytes,
    Guid UploadedBy,
    DateTimeOffset CreatedAt);

public sealed record AttachmentDownload(AttachmentDto Metadata, Stream Content);

public sealed record RetentionPurgeDto(int Deleted);

public sealed record ContactDto(
    Guid Id,
    Guid CustomerId,
    string FullName,
    string Email,
    string Phone,
    string Position,
    bool IsPrimary,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record CreateAssetRequest(
    Guid CustomerId,
    Guid? EquipmentModelId,
    string Name,
    string Manufacturer,
    string ModelName,
    string SerialNumber,
    DateOnly? PurchasedOn,
    DateOnly? WarrantyUntil,
    string Location,
    string Specifications);

public sealed record UpdateAssetRequest(
    Guid? EquipmentModelId,
    string Name,
    string Manufacturer,
    string ModelName,
    string SerialNumber,
    DateOnly? PurchasedOn,
    DateOnly? WarrantyUntil,
    string Location,
    string Specifications,
    string? InventoryNumber);

public sealed record AssetReasonRequest(string Reason);

public sealed record CreateServiceRequestRequest(
    Guid CustomerId,
    Guid AssetId,
    string Description,
    ServicePriority Priority,
    Guid? CustomerContactId = null);

public sealed record CreateWorkOrderRequest(Guid ServiceRequestId, Guid TechnicianId);

public sealed record RejectServiceRequestRequest(string Reason);

public sealed record ServiceRequestReasonRequest(string Reason);

public sealed record DiagnosisRequest(
    string Diagnosis,
    decimal LaborCost,
    decimal PartsCost);

public sealed record AddEstimateItemRequest(
    string Kind,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    Guid? PartId = null);

public sealed record RejectEstimateVersionRequest(string Reason);

public sealed record DeclineRepairRequest(string Reason);

public sealed record CreateAppointmentRequest(
    Guid TechnicianId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Note = null);

public sealed record RescheduleAppointmentRequest(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Note = null);

public sealed record AppointmentDto(
    Guid Id,
    Guid WorkOrderId,
    Guid TechnicianId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Status,
    string Note);

public sealed record ScheduleWorkFromAppointmentRequest(DateTimeOffset ScheduledAt);

public sealed record StartWorkLogRequest(string? Comment = null);

public sealed record WorkLogDto(
    Guid Id,
    Guid WorkOrderId,
    Guid TechnicianId,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int? Minutes,
    string Comment);

public sealed record AddRepairTaskRequest(string? Description, decimal PlannedHours);

public sealed record UpdateRepairTaskRequest(string? Description, decimal PlannedHours);

public sealed record CancelRepairTaskRequest(string? Reason);

public sealed record RepairTaskDto(
    Guid Id,
    Guid WorkOrderId,
    string Description,
    decimal PlannedHours,
    decimal? ActualHours,
    string Status,
    DateTimeOffset CreatedAt,
    string? ClientKey);

public sealed record NotificationDto(
    Guid Id,
    Guid UserId,
    string Type,
    string Title,
    string Body,
    string EntityType,
    Guid EntityId,
    DateTimeOffset? ReadAt,
    DateTimeOffset CreatedAt);

public sealed record AddDiagnosticRequest(
    string FaultCategory,
    string Conclusion,
    string? Complexity = null,
    decimal? EstimatedHours = null);

public sealed record DiagnosticDto(
    Guid Id,
    Guid WorkOrderId,
    Guid AuthorId,
    string FaultCategory,
    string Conclusion,
    string Complexity,
    decimal? EstimatedHours,
    bool IsFinal,
    DateTimeOffset CreatedAt);

public sealed record EstimateItemDto(
    Guid Id,
    string Kind,
    string Description,
    Guid? PartId,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record EstimateDto(
    Guid Id,
    Guid WorkOrderId,
    int Version,
    string Status,
    decimal LaborTotal,
    decimal PartsTotal,
    decimal ExtraTotal,
    decimal Total,
    string Currency,
    decimal TaxRate,
    decimal TaxAmount,
    decimal TotalWithTax,
    DateOnly? ValidUntil,
    Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    string RejectionReason,
    DateTimeOffset CreatedAt,
    IReadOnlyList<EstimateItemDto> Items);

public sealed record CreateEstimateDraftRequest(
    string? Currency = null,
    decimal? TaxRate = null,
    DateOnly? ValidUntil = null);

public sealed record SetEstimateTermsRequest(
    decimal TaxRate,
    DateOnly? ValidUntil = null);

public sealed record ScheduleWorkOrderRequest(
    Guid TechnicianId,
    string TechnicianName,
    DateTimeOffset ScheduledAt);

public sealed record CompleteWorkOrderRequest(
    string RepairResult,
    int WarrantyDays);

public sealed record FailQualityRequest(string Reason);

public sealed record CancelWorkOrderRequest(
    string Reason,
    string Initiator = "SERVICE_CENTER",
    string ReasonCode = "OTHER");

public sealed record SystemCancelWorkOrderRequest(
    string Reason,
    string ReasonCode = "OTHER");

public sealed record CreatePartRequest(
    string Sku,
    string Name,
    string Unit,
    decimal UnitPrice);

public sealed record ReservePartRequest(Guid PartId, int Quantity);
