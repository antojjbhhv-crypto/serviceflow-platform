using ServiceFlow.Domain.Operations;

namespace ServiceFlow.Application.Operations;

public interface IOperationsRepository
{
    Task<Guid?> GetUserBranchAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetAccessibleBranchIdsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<long> AllocateBusinessNumberAsync(
        string entityKind,
        int year,
        CancellationToken cancellationToken);

    Task<bool> HasCustomerMembershipAsync(
        Guid customerId,
        Guid userId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Customer>> GetCustomersAsync(
        string? search,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<Customer?> GetCustomerAsync(Guid id, CancellationToken cancellationToken);

    Task<Customer?> LockCustomerAsync(Guid id, CancellationToken cancellationToken);

    Task LockCustomerAssetsAsync(Guid customerId, CancellationToken cancellationToken);

    Task AddCustomerAsync(Customer customer, CancellationToken cancellationToken);

    Task AddAttachmentAsync(Attachment attachment, CancellationToken cancellationToken);

    Task<Attachment?> GetAttachmentAsync(Guid id, CancellationToken cancellationToken);

    Task<Attachment?> LockAttachmentAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Attachment>> GetAttachmentsAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken);

    Task RemoveAttachmentAsync(Attachment attachment, CancellationToken cancellationToken);

    Task<IReadOnlyList<CustomerContact>> GetContactsAsync(
        Guid customerId,
        CancellationToken cancellationToken);

    Task<CustomerContact?> GetContactAsync(
        Guid customerId,
        Guid contactId,
        CancellationToken cancellationToken);

    Task AddContactAsync(CustomerContact contact, CancellationToken cancellationToken);

    Task ClearPrimaryContactsAsync(
        Guid customerId,
        Guid? exceptContactId,
        CancellationToken cancellationToken);

    Task<bool> HasActiveCustomerWorkAsync(Guid customerId, CancellationToken cancellationToken);

    Task<bool> HasNonRetiredCustomerAssetsAsync(Guid customerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Asset>> GetAssetsAsync(
        Guid? customerId,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<Asset?> GetAssetAsync(Guid id, CancellationToken cancellationToken);

    Task<Asset?> LockAssetAsync(Guid id, CancellationToken cancellationToken);

    Task<EquipmentModelSelection?> LockEquipmentModelAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> IsCategoryChainActiveAsync(Guid categoryId, CancellationToken cancellationToken);

    Task<bool> HasActiveAssetWorkAsync(Guid assetId, CancellationToken cancellationToken);

    Task AddAssetAsync(Asset asset, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceRequest>> GetServiceRequestsAsync(
        string? status,
        string? search,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<ServiceRequest?> GetServiceRequestAsync(Guid id, CancellationToken cancellationToken);

    Task<ServiceRequest?> LockServiceRequestAsync(Guid id, CancellationToken cancellationToken);

    Task<Guid?> GetServiceRequestCustomerIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Guid?> GetWorkOrderServiceRequestIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Guid?> GetWorkOrderBranchIdAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task<bool> HasActiveWorkOrderAsync(Guid serviceRequestId, CancellationToken cancellationToken);

    Task<bool> HasAssignedActiveWorkOrderAsync(Guid serviceRequestId, CancellationToken cancellationToken);

    Task<TechnicianAssignmentCandidate?> GetAvailableTechnicianAsync(
        Guid technicianId,
        Guid branchId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TechnicianSummary>> GetTechniciansAsync(
        Guid? branchId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task AddServiceRequestAsync(ServiceRequest request, CancellationToken cancellationToken);

    Task<int> CountServiceRequestsAsync(CancellationToken cancellationToken);

    Task<int> CountWorkOrdersAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkOrder>> GetWorkOrdersAsync(
        string? status,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<WorkOrder?> GetWorkOrderAsync(Guid id, CancellationToken cancellationToken);

    Task<WorkOrder?> LockWorkOrderAsync(Guid id, CancellationToken cancellationToken);

    Task AddWorkOrderAsync(WorkOrder workOrder, CancellationToken cancellationToken);

    Task AddWorkOrderPartsCostAsync(Guid workOrderId, decimal amount, CancellationToken cancellationToken);

    Task<IReadOnlyList<Estimate>> GetEstimatesAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task<Estimate?> GetEstimateAsync(Guid id, CancellationToken cancellationToken);

    Task<Estimate?> LockEstimateAsync(Guid id, CancellationToken cancellationToken);

    Task<int> GetNextEstimateVersionAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task<bool> HasApprovedEstimateAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task<bool> PartExistsAsync(Guid partId, CancellationToken cancellationToken);

    Task AddEstimateAsync(Estimate estimate, CancellationToken cancellationToken);

    Task<int> UpdateEstimateTotalsAsync(
        Guid estimateId,
        decimal laborTotal,
        decimal partsTotal,
        decimal extraTotal,
        decimal total,
        decimal taxRate,
        decimal taxAmount,
        decimal totalWithTax,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task<Diagnostic?> GetDiagnosticAsync(Guid id, CancellationToken cancellationToken);

    Task<Diagnostic?> LockDiagnosticAsync(Guid id, CancellationToken cancellationToken);

    Task<Diagnostic?> GetFinalDiagnosticAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task<bool> HasFinalDiagnosticAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task AddDiagnosticAsync(Diagnostic diagnostic, CancellationToken cancellationToken);

    Task<IReadOnlyList<Appointment>> GetAppointmentsAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<Appointment?> GetAppointmentAsync(Guid id, CancellationToken cancellationToken);

    Task<Appointment?> LockAppointmentAsync(Guid id, CancellationToken cancellationToken);

    Task LockTechnicianScheduleAsync(Guid technicianId, CancellationToken cancellationToken);

    Task<bool> HasOverlappingAppointmentsAsync(
        Guid technicianId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        Guid? excludeAppointmentId,
        CancellationToken cancellationToken);

    Task AddAppointmentAsync(Appointment appointment, CancellationToken cancellationToken);

    Task<IReadOnlyList<Notification>> GetNotificationsAsync(
        Guid userId,
        bool? unreadOnly,
        int skip,
        int take,
        CancellationToken cancellationToken);

    Task<Notification?> GetNotificationAsync(Guid id, CancellationToken cancellationToken);

    Task<Notification?> LockNotificationAsync(Guid id, CancellationToken cancellationToken);

    Task AddNotificationAsync(Notification notification, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkLog>> GetWorkLogsAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<WorkLog?> GetWorkLogAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> HasOpenWorkLogAsync(Guid workOrderId, Guid technicianId, CancellationToken cancellationToken);

    Task<WorkLog?> LockOpenWorkLogAsync(
        Guid workOrderId,
        Guid technicianId,
        CancellationToken cancellationToken);

    Task AddWorkLogAsync(WorkLog workLog, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepairTask>> GetRepairTasksAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<RepairTask?> GetRepairTaskAsync(Guid id, CancellationToken cancellationToken);

    Task<RepairTask?> LockRepairTaskAsync(Guid id, CancellationToken cancellationToken);

    Task<RepairTask?> GetRepairTaskByClientKeyAsync(
        Guid workOrderId,
        string clientKey,
        CancellationToken cancellationToken);

    Task<bool> HasOpenRepairTasksAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RepairTask>> LockOpenRepairTasksAsync(Guid workOrderId, CancellationToken cancellationToken);

    Task AddRepairTaskAsync(RepairTask repairTask, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetCustomerAccountUserIdsAsync(Guid customerId, CancellationToken cancellationToken);

    Task AddEstimateItemAsync(EstimateItem item, CancellationToken cancellationToken);

    Task RemoveEstimateItemAsync(EstimateItem item, CancellationToken cancellationToken);

    Task<int> CountWorkOrdersByStatusAsync(
        WorkOrderStatus status,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Part>> GetPartsAsync(CancellationToken cancellationToken);

    Task<Part?> GetPartAsync(Guid id, CancellationToken cancellationToken);

    Task AddPartAsync(Part part, CancellationToken cancellationToken);

    Task<IReadOnlyList<PartReservation>> GetReservationsAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);

    Task<PartReservation?> GetReservationAsync(Guid id, CancellationToken cancellationToken);

    Task<PartReservation?> GetReservationForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<PartReservation?> GetReservationForWorkOrderPartAsync(
        Guid workOrderId,
        Guid partId,
        CancellationToken cancellationToken);

    Task<PartReservation?> GetReservationForWorkOrderPartForUpdateAsync(
        Guid workOrderId,
        Guid partId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PartReservation>> LockReservationsForWorkOrderAsync(
        Guid workOrderId,
        CancellationToken cancellationToken);

    Task AddReservationAsync(PartReservation reservation, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditLog>> GetAuditLogsAsync(
        int skip,
        int take,
        CancellationToken cancellationToken);

    Task AddAuditAsync(AuditLog auditLog, CancellationToken cancellationToken);

    Task AddOutboxAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken);

    Task<int> PurgeExpiredAuditLogsAsync(CancellationToken cancellationToken);

    Task<DashboardSnapshot> GetDashboardAsync(
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken);
}

public sealed record EquipmentModelSelection(Guid Id, Guid CategoryId, bool IsActive);

public sealed record TechnicianAssignmentCandidate(Guid Id, string DisplayName);

public sealed record TechnicianSummary(Guid Id, string DisplayName, Guid? BranchId);

public sealed record DashboardSnapshot(
    int Customers,
    int Assets,
    int OpenRequests,
    int ActiveWorkOrders,
    int CompletedWorkOrders,
    decimal TotalRepairCost);

public sealed record InventoryReservationRequest(
    string RequestId,
    string WarehouseId,
    IReadOnlyList<InventoryReservationItem> Items,
    string? PayloadHash = null,
    Guid? WorkOrderId = null);

public sealed record InventoryReservationItem(string Sku, int Quantity);

public sealed record InventoryReservationResult(
    string RequestId,
    string Status,
    string? ReservationId,
    IReadOnlyList<InventoryReservationItemResult> Items,
    string? Error);

public sealed record InventoryReservationItemResult(string Sku, int Reserved, int Requested = 0);

public sealed record InventoryReleaseRequest(string? RequestId = null, string? Reason = null);

public sealed record InventoryReleaseResult(string ReservationId, string Status);

public sealed record InventoryReservationState(
    string ReservationId,
    string? RequestId,
    string Status,
    IReadOnlyList<InventoryReservationItemResult> Items,
    string? Error = null);

public interface IInventoryClient
{
    Task<InventoryReservationResult> ReserveAsync(
        InventoryReservationRequest request,
        CancellationToken cancellationToken);

    Task ReleaseAsync(string reservationId, CancellationToken cancellationToken);

    async Task<InventoryReleaseResult?> ReleaseAsync(
        string reservationId,
        InventoryReleaseRequest request,
        CancellationToken cancellationToken)
    {
        await ReleaseAsync(reservationId, cancellationToken);
        return new InventoryReleaseResult(reservationId, "released");
    }

    Task<InventoryReservationState?> ReconcileAsync(
        string reservationId,
        CancellationToken cancellationToken) =>
        Task.FromResult<InventoryReservationState?>(null);
}
