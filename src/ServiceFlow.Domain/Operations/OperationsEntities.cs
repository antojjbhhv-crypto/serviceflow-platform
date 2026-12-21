using ServiceFlow.Domain.SharedKernel;

namespace ServiceFlow.Domain.Operations;

public enum CustomerStatus
{
    Active,
    Inactive
}

public enum CustomerKind
{
    Person,
    Company
}

public enum AssetStatus
{
    Active,
    OutOfService,
    Retired
}

public enum ServicePriority
{
    Low,
    Normal,
    High,
    Critical
}

public enum ServiceRequestStatus
{
    New,
    Triaged,
    Rejected,
    Accepted,
    InProgress,
    WaitingCustomer,
    WaitingParts,
    Resolved,
    Closed
}

public enum WorkOrderStatus
{
    Draft,
    Diagnosis,
    AwaitingApproval,
    Rejected,
    Approved,
    WaitingParts,
    Scheduled,
    InProgress,
    QualityCheck,
    Rework,
    Completed,
    Delivered,
    Cancelled
}

public enum EstimateDecision
{
    Pending,
    Approved,
    Rejected
}

public enum ReservationStatus
{
    Pending,
    Reserved,
    Partial,
    Failed,
    Timeout,
    PendingRelease,
    ReleaseFailed,
    Released,
    Cancelled
}

public sealed class Customer : Entity
{
    private Customer()
        : base(Guid.NewGuid())
    {
        Kind = CustomerKind.Company;
    }

    private Customer(Guid id, Guid branchId, string name, string contactPerson, string phone, string email, string address)
        : base(id)
    {
        BranchId = branchId;
        Kind = CustomerKind.Company;
        Name = name;
        ContactPerson = contactPerson;
        Phone = phone;
        Email = email;
        Address = address;
        Status = CustomerStatus.Active;
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public Guid BranchId { get; private set; }

    public CustomerKind Kind { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string ContactPerson { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Address { get; private set; } = string.Empty;

    public CustomerStatus Status { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public Guid? ArchivedBy { get; private set; }

    public string? ArchiveReason { get; private set; }

    public DateTimeOffset? AnonymizedAt { get; private set; }

    public Guid? AnonymizedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Customer Create(
        Guid branchId,
        string name,
        string contactPerson,
        string phone,
        string email,
        string address)
    {
        if (branchId == Guid.Empty)
        {
            throw new ArgumentException("Branch id must not be empty.", nameof(branchId));
        }

        return new Customer(
            Guid.NewGuid(),
            branchId,
            Required(name, nameof(name)),
            Optional(contactPerson),
            Optional(phone),
            Optional(email),
            Optional(address));
    }

    public bool IsArchived => ArchivedAt is not null;

    public bool IsAnonymized => AnonymizedAt is not null;

    public void Update(string name, string contactPerson, string phone, string email, string address)
    {
        EnsureNotArchived();
        Name = Required(name, nameof(name));
        ContactPerson = Optional(contactPerson);
        Phone = Optional(phone);
        Email = Optional(email);
        Address = Optional(address);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Deactivate()
    {
        EnsureNotArchived();

        if (Status != CustomerStatus.Active)
        {
            throw new InvalidOperationException("Customer is already inactive.");
        }

        Status = CustomerStatus.Inactive;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Activate()
    {
        EnsureNotArchived();

        if (Status != CustomerStatus.Inactive)
        {
            throw new InvalidOperationException("Customer is already active.");
        }

        Status = CustomerStatus.Active;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Archive(Guid archivedBy, string reason, DateTimeOffset archivedAt)
    {
        EnsureNotArchived();

        if (archivedBy == Guid.Empty)
        {
            throw new ArgumentException("Archived-by user id must not be empty.", nameof(archivedBy));
        }

        if (Status != CustomerStatus.Inactive)
        {
            throw new InvalidOperationException("Only inactive customer can be archived.");
        }

        ArchivedBy = archivedBy;
        ArchiveReason = Required(reason, nameof(reason));
        ArchivedAt = archivedAt;
        UpdatedAt = archivedAt;
    }

    public void Anonymize(Guid anonymizedBy, DateTimeOffset anonymizedAt)
    {
        if (!IsArchived)
        {
            throw new InvalidOperationException("Only archived customer can be anonymized.");
        }

        if (IsAnonymized)
        {
            throw new InvalidOperationException("Customer is already anonymized.");
        }

        if (anonymizedBy == Guid.Empty)
        {
            throw new ArgumentException("Anonymized-by user id must not be empty.", nameof(anonymizedBy));
        }

        Name = $"Anonymized customer {Id:N}";
        ContactPerson = string.Empty;
        Phone = string.Empty;
        Email = string.Empty;
        Address = string.Empty;
        ArchiveReason = null;
        AnonymizedBy = anonymizedBy;
        AnonymizedAt = anonymizedAt;
        UpdatedAt = anonymizedAt;
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new InvalidOperationException("Archived customer is immutable.");
        }
    }

    internal static string Required(string? value, string name)
    {
        var normalized = value?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Value must not be empty.", name);
        }

        return normalized;
    }

    internal static string Optional(string? value) => value?.Trim() ?? string.Empty;
}

public sealed class Asset : Entity
{
    private Asset()
        : base(Guid.NewGuid())
    {
    }

    private Asset(
        Guid id,
        Guid customerId,
        Guid? equipmentModelId,
        string name,
        string manufacturer,
        string modelName,
        string serialNumber,
        DateOnly? purchasedOn,
        DateOnly? warrantyUntil,
        string location,
        string specifications)
        : base(id)
    {
        CustomerId = customerId;
        EquipmentModelId = equipmentModelId;
        Name = name;
        Manufacturer = manufacturer;
        ModelName = modelName;
        SerialNumber = serialNumber;
        PurchasedOn = purchasedOn;
        WarrantyUntil = warrantyUntil;
        Location = location;
        Specifications = specifications;
        Status = AssetStatus.Active;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid CustomerId { get; private set; }

    public Guid? EquipmentModelId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Manufacturer { get; private set; } = string.Empty;

    public string ModelName { get; private set; } = string.Empty;

    public string SerialNumber { get; private set; } = string.Empty;

    public string? InventoryNumber { get; private set; }

    public DateOnly? PurchasedOn { get; private set; }

    public DateOnly? WarrantyUntil { get; private set; }

    public string Location { get; private set; } = string.Empty;

    public string Specifications { get; private set; } = string.Empty;

    public AssetStatus Status { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public Guid? ArchivedBy { get; private set; }

    public string? ArchiveReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsArchived => ArchivedAt is not null;

    public Customer? Customer { get; private set; }

    public static Asset Create(
        Guid customerId,
        Guid? equipmentModelId,
        string name,
        string manufacturer,
        string modelName,
        string serialNumber,
        DateOnly? purchasedOn,
        DateOnly? warrantyUntil,
        string location,
        string specifications)
    {
        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Customer id must not be empty.", nameof(customerId));
        }

        if (equipmentModelId == Guid.Empty)
        {
            equipmentModelId = null;
        }

        if (purchasedOn is { } purchased && warrantyUntil is { } warranty && warranty < purchased)
        {
            throw new ArgumentException(
                "Warranty until must not be earlier than purchased on.",
                nameof(warrantyUntil));
        }

        return new Asset(
            Guid.NewGuid(),
            customerId,
            equipmentModelId,
            Customer.Required(name, nameof(name)),
            Customer.Optional(manufacturer),
            Customer.Optional(modelName),
            Customer.Required(serialNumber, nameof(serialNumber)),
            purchasedOn,
            warrantyUntil,
            Customer.Optional(location),
            Customer.Optional(specifications));
    }

    public void Update(
        Guid? equipmentModelId,
        string name,
        string manufacturer,
        string modelName,
        string serialNumber,
        DateOnly? purchasedOn,
        DateOnly? warrantyUntil,
        string location,
        string specifications,
        string? inventoryNumber)
    {
        EnsureNotArchived();

        if (purchasedOn is { } purchased && warrantyUntil is { } warranty && warranty < purchased)
        {
            throw new ArgumentException(
                "Warranty until must not be earlier than purchased on.",
                nameof(warrantyUntil));
        }

        EquipmentModelId = equipmentModelId == Guid.Empty ? null : equipmentModelId;
        Name = Customer.Required(name, nameof(name));
        Manufacturer = Customer.Optional(manufacturer);
        ModelName = Customer.Optional(modelName);
        SerialNumber = Customer.Required(serialNumber, nameof(serialNumber));
        InventoryNumber = inventoryNumber is null
            ? null
            : Customer.Required(inventoryNumber, nameof(inventoryNumber));
        PurchasedOn = purchasedOn;
        WarrantyUntil = warrantyUntil;
        Location = Customer.Optional(location);
        Specifications = Customer.Optional(specifications);
    }

    public void MarkOutOfService()
    {
        EnsureNotArchived();

        if (Status != AssetStatus.Active)
        {
            throw new InvalidOperationException("Only active asset can be marked out of service.");
        }

        Status = AssetStatus.OutOfService;
    }

    public void ReturnToService()
    {
        EnsureNotArchived();

        if (Status != AssetStatus.OutOfService)
        {
            throw new InvalidOperationException("Only out-of-service asset can be returned to service.");
        }

        Status = AssetStatus.Active;
    }

    public void Retire()
    {
        EnsureNotArchived();

        if (Status == AssetStatus.Retired)
        {
            throw new InvalidOperationException("Asset is already retired.");
        }

        Status = AssetStatus.Retired;
    }

    public void Activate() => ReturnToService();

    public void Archive(Guid archivedBy, string reason, DateTimeOffset archivedAt)
    {
        EnsureNotArchived();

        if (archivedBy == Guid.Empty)
        {
            throw new ArgumentException("Archived-by user id must not be empty.", nameof(archivedBy));
        }

        if (Status != AssetStatus.Retired)
        {
            throw new InvalidOperationException("Only retired asset can be archived.");
        }

        ArchivedBy = archivedBy;
        ArchiveReason = Customer.Required(reason, nameof(reason));
        ArchivedAt = archivedAt;
    }

    private void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new InvalidOperationException("Archived asset is immutable.");
        }
    }
}

public sealed class ServiceRequest : Entity
{
    private ServiceRequest()
        : base(Guid.NewGuid())
    {
    }

    private ServiceRequest(
        Guid id,
        string number,
        Guid customerId,
        Guid assetId,
        Guid branchId,
        string description,
        ServicePriority priority,
        Guid createdByUserId,
        Guid? customerContactId)
        : base(id)
    {
        Number = number;
        CustomerId = customerId;
        AssetId = assetId;
        BranchId = branchId;
        Description = description;
        Priority = priority;
        Status = ServiceRequestStatus.New;
        CreatedByUserId = createdByUserId;
        CustomerContactId = customerContactId;
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public string Number { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public Guid AssetId { get; private set; }

    public Guid BranchId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public ServicePriority Priority { get; private set; }

    public ServiceRequestStatus Status { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public Guid? CustomerContactId { get; private set; }

    public Guid? DispatcherId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public string ClosedReason { get; private set; } = string.Empty;

    public string ReopenedReason { get; private set; } = string.Empty;

    public Customer? Customer { get; private set; }

    public Asset? Asset { get; private set; }

    public static ServiceRequest Create(
        string number,
        Guid customerId,
        Guid assetId,
        Guid branchId,
        string description,
        ServicePriority priority,
        Guid createdByUserId,
        Guid? customerContactId = null)
    {
        return new ServiceRequest(
            Guid.NewGuid(),
            Customer.Required(number, nameof(number)),
            customerId,
            assetId,
            branchId,
            Customer.Required(description, nameof(description)),
            priority,
            createdByUserId,
            customerContactId == Guid.Empty ? null : customerContactId);
    }

    public void Triage(Guid dispatcherId)
    {
        Require(ServiceRequestStatus.New);
        DispatcherId = dispatcherId;
        Status = ServiceRequestStatus.Triaged;
        Touch();
    }

    public void SetNumber(string number) => Number = Customer.Required(number, nameof(number));

    public void Accept()
    {
        Require(ServiceRequestStatus.Triaged);
        Status = ServiceRequestStatus.Accepted;
        Touch();
    }

    public void Reject()
    {
        Require(ServiceRequestStatus.Triaged);
        Status = ServiceRequestStatus.Rejected;
        Touch();
    }

    public void Start()
    {
        Require(ServiceRequestStatus.Accepted, ServiceRequestStatus.WaitingParts);
        Status = ServiceRequestStatus.InProgress;
        Touch();
    }

    public void WaitForParts()
    {
        Require(ServiceRequestStatus.Accepted, ServiceRequestStatus.InProgress);
        Status = ServiceRequestStatus.WaitingParts;
        Touch();
    }

    public void WaitForCustomer()
    {
        Require(ServiceRequestStatus.InProgress);
        Status = ServiceRequestStatus.WaitingCustomer;
        Touch();
    }

    public void Resume()
    {
        Require(ServiceRequestStatus.WaitingCustomer, ServiceRequestStatus.WaitingParts);
        Status = ServiceRequestStatus.InProgress;
        Touch();
    }

    public void Resolve()
    {
        Require(ServiceRequestStatus.InProgress);
        Status = ServiceRequestStatus.Resolved;
        Touch();
    }

    public void MarkWaitingForCustomer()
    {
        Require(ServiceRequestStatus.Accepted, ServiceRequestStatus.InProgress);
        Status = ServiceRequestStatus.WaitingCustomer;
        Touch();
    }

    public void MarkEstimateApproved(bool workStarted)
    {
        Require(ServiceRequestStatus.WaitingCustomer);
        Status = workStarted ? ServiceRequestStatus.InProgress : ServiceRequestStatus.Accepted;
        Touch();
    }

    public void MarkWaitingForParts()
    {
        Require(ServiceRequestStatus.InProgress);
        Status = ServiceRequestStatus.WaitingParts;
        Touch();
    }

    public void MarkPartsReceived()
    {
        Require(ServiceRequestStatus.WaitingParts);
        Status = ServiceRequestStatus.InProgress;
        Touch();
    }

    public void MarkWorkStarted()
    {
        Require(ServiceRequestStatus.Accepted);
        Status = ServiceRequestStatus.InProgress;
        Touch();
    }

    public void ReturnToTriage()
    {
        Require(
            ServiceRequestStatus.Accepted,
            ServiceRequestStatus.InProgress,
            ServiceRequestStatus.WaitingCustomer,
            ServiceRequestStatus.WaitingParts);
        Status = ServiceRequestStatus.Triaged;
        Touch();
    }

    public void CloseWithoutResolution(string? reason = null)
    {
        Require(ServiceRequestStatus.WaitingCustomer);
        Status = ServiceRequestStatus.Closed;
        ClosedAt = DateTimeOffset.UtcNow;
        ClosedReason = string.IsNullOrWhiteSpace(reason)
            ? "Repair refused by the customer."
            : NormalizeReason(reason, nameof(reason));
        Touch();
    }

    public void CloseForRepairDeclined(string? reason = null)
    {
        Require(ServiceRequestStatus.WaitingCustomer);
        Status = ServiceRequestStatus.Closed;
        ClosedAt = DateTimeOffset.UtcNow;
        ClosedReason = string.IsNullOrWhiteSpace(reason)
            ? "Repair declined by the customer."
            : NormalizeReason(reason, nameof(reason));
        Touch();
    }

    public void Close(string reason)
    {
        Require(ServiceRequestStatus.Resolved);
        ClosedReason = NormalizeReason(reason, nameof(reason));
        Status = ServiceRequestStatus.Closed;
        ClosedAt = DateTimeOffset.UtcNow;
        Touch();
    }

    public void CloseForCustomerCancellation(string reason)
    {
        Require(
            ServiceRequestStatus.Accepted,
            ServiceRequestStatus.WaitingCustomer,
            ServiceRequestStatus.InProgress,
            ServiceRequestStatus.WaitingParts);
        ClosedReason = NormalizeReason(reason, nameof(reason));
        Status = ServiceRequestStatus.Closed;
        ClosedAt = DateTimeOffset.UtcNow;
        Touch();
    }

    public void Reopen(string reason)
    {
        Require(ServiceRequestStatus.Closed);
        ReopenedReason = NormalizeReason(reason, nameof(reason));
        Status = ServiceRequestStatus.Triaged;
        ClosedAt = null;
        ClosedReason = string.Empty;
        Touch();
    }

    private static string NormalizeReason(string reason, string paramName)
    {
        var normalized = reason?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Reason is required.", paramName);
        }

        if (normalized.Length > 1000)
        {
            throw new ArgumentException("Reason must not exceed 1000 characters.", paramName);
        }

        return normalized;
    }

    private void Require(params ServiceRequestStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new InvalidOperationException(
                $"Service request {Number} cannot transition from {Status}.");
        }
    }

    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}

public sealed class WorkOrder : Entity
{
    private WorkOrder()
        : base(Guid.NewGuid())
    {
    }

    private WorkOrder(Guid id, string number, Guid serviceRequestId)
        : base(id)
    {
        Number = number;
        ServiceRequestId = serviceRequestId;
        Status = WorkOrderStatus.Draft;
        EstimateDecision = EstimateDecision.Pending;
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public string Number { get; private set; } = string.Empty;

    public Guid ServiceRequestId { get; private set; }

    public Guid? TechnicianId { get; private set; }

    public string TechnicianName { get; private set; } = string.Empty;

    public WorkOrderStatus Status { get; private set; }

    public DateTimeOffset? ScheduledAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public string Diagnosis { get; private set; } = string.Empty;

    public string RepairResult { get; private set; } = string.Empty;

    public string ReworkReason { get; private set; } = string.Empty;

    public int WarrantyDays { get; private set; }

    public decimal LaborCost { get; private set; }

    public decimal PartsCost { get; private set; }

    public decimal TotalCost => LaborCost + PartsCost;

    public EstimateDecision EstimateDecision { get; private set; }

    public string? CancelReason { get; private set; }

    public string? CancelInitiator { get; private set; }

    public string? CancelReasonCode { get; private set; }

    public Guid? CancelledBy { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public ServiceRequest? ServiceRequest { get; private set; }

    public static WorkOrder Create(string number, Guid serviceRequestId)
    {
        return new WorkOrder(
            Guid.NewGuid(),
            Customer.Required(number, nameof(number)),
            serviceRequestId);
    }

    public void SetNumber(string number) => Number = Customer.Required(number, nameof(number));

    public void StartDiagnosis()
    {
        Require(WorkOrderStatus.Draft);
        Status = WorkOrderStatus.Diagnosis;
        Touch();
    }

    public void CompleteDiagnosis(string diagnosis, decimal laborCost, decimal partsCost)
    {
        Require(WorkOrderStatus.Diagnosis);
        Diagnosis = Customer.Required(diagnosis, nameof(diagnosis));

        if (laborCost < 0 || partsCost < 0)
        {
            throw new ArgumentException("Costs must not be negative.");
        }

        LaborCost = decimal.Round(laborCost, 2);
        PartsCost = decimal.Round(partsCost, 2);
        Status = WorkOrderStatus.AwaitingApproval;
        EstimateDecision = EstimateDecision.Pending;
        Touch();
    }

    /// <summary>
    /// Versioned-estimate entry point (M2 §11.6): finalizes diagnosis without
    /// inventing legacy labor/parts costs. Costs are taken from the approved
    /// Estimate version through <see cref="ApplyApprovedEstimate"/>.
    /// </summary>
    public void CompleteDiagnosis(string diagnosis)
    {
        Require(WorkOrderStatus.Diagnosis);
        Diagnosis = Customer.Required(diagnosis, nameof(diagnosis));
        Status = WorkOrderStatus.AwaitingApproval;
        EstimateDecision = EstimateDecision.Pending;
        Touch();
    }

    public void ApplyApprovedEstimate(decimal laborTotal, decimal partsTotal, decimal extraTotal)
    {
        if (laborTotal < 0 || partsTotal < 0 || extraTotal < 0)
        {
            throw new ArgumentException("Estimate totals must not be negative.");
        }

        LaborCost = decimal.Round(laborTotal, 2);
        PartsCost = decimal.Round(partsTotal + extraTotal, 2);
        Touch();
    }

    public void MarkEstimateDecisionApproved()
    {
        Require(WorkOrderStatus.AwaitingApproval);
        EstimateDecision = EstimateDecision.Approved;
        Status = WorkOrderStatus.Approved;
        Touch();
    }

    public void MarkEstimateDecisionRejected()
    {
        Require(WorkOrderStatus.AwaitingApproval);
        EstimateDecision = EstimateDecision.Rejected;
        Status = WorkOrderStatus.Rejected;
        Touch();
    }

    public void ApproveEstimate()
    {
        Require(WorkOrderStatus.AwaitingApproval);
        EstimateDecision = EstimateDecision.Approved;
        Status = WorkOrderStatus.Approved;
        Touch();
    }

    public void RejectEstimate()
    {
        Require(WorkOrderStatus.AwaitingApproval);
        EstimateDecision = EstimateDecision.Rejected;
        Status = WorkOrderStatus.Rejected;
        Touch();
    }

    public void ScheduleFromAppointment()
    {
        Require(WorkOrderStatus.Approved, WorkOrderStatus.WaitingParts);
        Status = WorkOrderStatus.Scheduled;
        Touch();
    }

    public void WaitForParts()
    {
        Require(WorkOrderStatus.Approved, WorkOrderStatus.Scheduled, WorkOrderStatus.InProgress);
        Status = WorkOrderStatus.WaitingParts;
        Touch();
    }

    public void AssignTechnician(Guid technicianId, string technicianName)
    {
        if (technicianId == Guid.Empty)
        {
            throw new ArgumentException("Technician id must not be empty.", nameof(technicianId));
        }

        if (Status is WorkOrderStatus.Delivered or WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected)
        {
            throw new InvalidOperationException(
                $"Technician cannot be assigned to work order {Number} in status {Status}.");
        }

        TechnicianId = technicianId;
        TechnicianName = Customer.Required(technicianName, nameof(technicianName));
        Touch();
    }

    public void Schedule(Guid technicianId, string technicianName, DateTimeOffset scheduledAt)
    {
        Require(WorkOrderStatus.Approved, WorkOrderStatus.WaitingParts);
        TechnicianId = technicianId;
        TechnicianName = Customer.Required(technicianName, nameof(technicianName));
        ScheduledAt = scheduledAt;
        Status = WorkOrderStatus.Scheduled;
        Touch();
    }

    public void Start()
    {
        Require(WorkOrderStatus.Scheduled, WorkOrderStatus.Rework);
        StartedAt = DateTimeOffset.UtcNow;
        Status = WorkOrderStatus.InProgress;
        Touch();
    }

    public void Complete(string repairResult, int warrantyDays)
    {
        Require(WorkOrderStatus.InProgress);
        RepairResult = Customer.Required(repairResult, nameof(repairResult));

        if (warrantyDays < 0)
        {
            throw new ArgumentException("Warranty days must not be negative.", nameof(warrantyDays));
        }

        WarrantyDays = warrantyDays;
        CompletedAt = DateTimeOffset.UtcNow;
        Status = WorkOrderStatus.QualityCheck;
        Touch();
    }

    public void PassQualityCheck()
    {
        Require(WorkOrderStatus.QualityCheck);
        Status = WorkOrderStatus.Completed;
        Touch();
    }

    /// <summary>
    /// S7.1 (ER §6.2, M2 §11.6): QUALITY_CHECK -> REWORK with a mandatory
    /// rework reason (REWORK_REASON_REQUIRED). The reason is validated here and
    /// stored in audit_logs by the application layer.
    /// </summary>
    public void FailQualityCheck(string reworkReason)
    {
        Require(WorkOrderStatus.QualityCheck);
        var normalized = reworkReason?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("REWORK_REASON_REQUIRED: rework reason is required.", nameof(reworkReason));
        }

        if (normalized.Length > 1000)
        {
            throw new ArgumentException("Rework reason must not exceed 1000 characters.", nameof(reworkReason));
        }

        ReworkReason = normalized;
        Status = WorkOrderStatus.Rework;
        Touch();
    }

    public void Deliver()
    {
        Require(WorkOrderStatus.Completed);
        Status = WorkOrderStatus.Delivered;
        Touch();
    }

    public void Cancel(
        string initiator,
        string reasonCode,
        string reason,
        Guid cancelledBy,
        DateTimeOffset cancelledAt)
    {
        if (Status is WorkOrderStatus.Delivered or WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected)
        {
            throw new InvalidOperationException($"Work order {Number} cannot be cancelled from {Status}.");
        }

        var normalizedInitiator = initiator?.Trim().ToUpperInvariant();
        if (normalizedInitiator is not ("SERVICE_CENTER" or "CUSTOMER" or "SYSTEM"))
        {
            throw new ArgumentException("Cancellation initiator must be SERVICE_CENTER, CUSTOMER or SYSTEM.", nameof(initiator));
        }

        var normalizedReasonCode = reasonCode?.Trim().ToUpperInvariant();
        if (normalizedReasonCode is not ("DUPLICATE" or "NOT_REPAIRABLE" or "CUSTOMER_DECLINED" or "PARTS_UNAVAILABLE" or "OTHER"))
        {
            throw new ArgumentException("Unsupported cancellation reason code.", nameof(reasonCode));
        }

        if (cancelledBy == Guid.Empty)
        {
            throw new ArgumentException("Cancelled-by user id must not be empty.", nameof(cancelledBy));
        }

        var normalizedReason = Customer.Required(reason, nameof(reason));
        if (normalizedReason.Length > 1000)
        {
            throw new ArgumentException("Cancellation reason must not exceed 1000 characters.", nameof(reason));
        }

        if (cancelledAt == default)
        {
            throw new ArgumentException("Cancellation timestamp is required.", nameof(cancelledAt));
        }

        CancelInitiator = normalizedInitiator;
        CancelReasonCode = normalizedReasonCode;
        CancelReason = normalizedReason;
        CancelledBy = cancelledBy;
        CancelledAt = cancelledAt;
        Status = WorkOrderStatus.Cancelled;
        Touch();
    }

    public void AddPartsCost(decimal amount)
    {
        if (amount < 0)
        {
            throw new ArgumentException("Amount must not be negative.", nameof(amount));
        }

        PartsCost = decimal.Round(PartsCost + amount, 2);
        Touch();
    }

    private void Require(params WorkOrderStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new InvalidOperationException(
                $"Work order {Number} cannot transition from {Status}.");
        }
    }

    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}

public sealed class Part : Entity
{
    private Part()
        : base(Guid.NewGuid())
    {
    }

    private Part(Guid id, string sku, string name, string unit, decimal unitPrice)
        : base(id)
    {
        Sku = sku;
        Name = name;
        Unit = unit;
        UnitPrice = unitPrice;
        IsActive = true;
    }

    public string Sku { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Unit { get; private set; } = string.Empty;

    public decimal UnitPrice { get; private set; }

    public bool IsActive { get; private set; }

    public static Part Create(string sku, string name, string unit, decimal unitPrice)
    {
        if (unitPrice < 0)
        {
            throw new ArgumentException("Unit price must not be negative.", nameof(unitPrice));
        }

        return new Part(
            Guid.NewGuid(),
            Customer.Required(sku, nameof(sku)),
            Customer.Required(name, nameof(name)),
            Customer.Required(unit, nameof(unit)),
            decimal.Round(unitPrice, 2));
    }
}

public sealed class PartReservation : Entity
{
    private PartReservation()
        : base(Guid.NewGuid())
    {
    }

    private PartReservation(Guid id, Guid workOrderId, Guid partId, int quantity)
        : base(id)
    {
        WorkOrderId = workOrderId;
        PartId = partId;
        Quantity = quantity;
        Status = ReservationStatus.Pending;
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public Guid WorkOrderId { get; private set; }

    public Guid PartId { get; private set; }

    public int Quantity { get; private set; }

    public ReservationStatus Status { get; private set; }

    public string ExternalReservationId { get; private set; } = string.Empty;

    public string FailureReason { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Part? Part { get; private set; }

    public WorkOrder? WorkOrder { get; private set; }

    public static PartReservation Create(Guid workOrderId, Guid partId, int quantity)
    {
        if (quantity <= 0)
        {
            throw new ArgumentException("Quantity must be positive.", nameof(quantity));
        }

        return new PartReservation(Guid.NewGuid(), workOrderId, partId, quantity);
    }

    public bool TryMarkReserved(string externalReservationId)
    {
        if (Status is not (ReservationStatus.Pending or ReservationStatus.Timeout))
        {
            return false;
        }

        MarkReserved(externalReservationId);
        return true;
    }

    public bool TryMarkFailed(string reason)
    {
        if (Status is not (ReservationStatus.Pending or ReservationStatus.Timeout))
        {
            return false;
        }

        MarkFailed(reason);
        return true;
    }

    public void MarkReserved(string externalReservationId)
    {
        Status = ReservationStatus.Reserved;
        ExternalReservationId = Customer.Required(externalReservationId, nameof(externalReservationId));
        FailureReason = string.Empty;
        Touch();
    }

    public void MarkFailed(string reason)
    {
        Status = ReservationStatus.Failed;
        FailureReason = Customer.Optional(reason);
        Touch();
    }

    public bool TryMarkTimedOut(string? externalReservationId, string reason)
    {
        if (Status is not (ReservationStatus.Pending or ReservationStatus.Timeout))
        {
            return false;
        }

        Status = ReservationStatus.Timeout;
        if (!string.IsNullOrWhiteSpace(externalReservationId))
        {
            ExternalReservationId = externalReservationId.Trim();
        }
        FailureReason = Customer.Optional(reason);
        Touch();
        return true;
    }

    public bool TryMarkPartial(string externalReservationId, int reservedQuantity, string reason)
    {
        if (Status is not (ReservationStatus.Pending or ReservationStatus.Timeout))
        {
            return false;
        }

        MarkPartial(externalReservationId, reservedQuantity, reason);
        return true;
    }

    public void MarkPartial(string externalReservationId, int reservedQuantity, string reason)
    {
        if (reservedQuantity <= 0 || reservedQuantity >= Quantity)
        {
            throw new ArgumentException("Partial quantity must be positive and below requested quantity.", nameof(reservedQuantity));
        }

        Status = ReservationStatus.Partial;
        ExternalReservationId = Customer.Required(externalReservationId, nameof(externalReservationId));
        FailureReason = Customer.Optional(reason);
        Touch();
    }

    public void Release()
    {
        if (Status == ReservationStatus.Reserved)
        {
            Status = ReservationStatus.Released;
            Touch();
        }
    }

    public void MarkPendingRelease()
    {
        if (Status is not (ReservationStatus.Reserved or ReservationStatus.Partial or ReservationStatus.ReleaseFailed))
        {
            throw new InvalidOperationException(
                $"Reservation {Id} cannot start release from {Status}.");
        }

        Status = ReservationStatus.PendingRelease;
        Touch();
    }

    public void MarkCancelled(string reason)
    {
        if (Status is ReservationStatus.Cancelled or ReservationStatus.Released)
        {
            return;
        }

        if (Status is not (ReservationStatus.Pending or ReservationStatus.Failed))
        {
            throw new InvalidOperationException(
                $"Reservation {Id} cannot be cancelled from {Status}.");
        }

        FailureReason = Customer.Optional(reason);
        Status = ReservationStatus.Cancelled;
        Touch();
    }

    /// <summary>
    /// Persists an external reservation that was confirmed after this reservation
    /// had already become terminally Cancelled. The local status deliberately stays
    /// Cancelled; ExternalReservationId is the durable compensation handle until
    /// the external release has been confirmed.
    /// </summary>
    public void RecordLateExternalReservation(string externalReservationId)
    {
        if (Status != ReservationStatus.Cancelled)
        {
            throw new InvalidOperationException(
                $"Reservation {Id} can record a late external reservation only while Cancelled.");
        }

        var normalized = Customer.Required(externalReservationId, nameof(externalReservationId));
        if (!string.IsNullOrWhiteSpace(ExternalReservationId) &&
            !string.Equals(ExternalReservationId, normalized, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Reservation {Id} already has a different pending late external reservation.");
        }

        ExternalReservationId = normalized;
        Touch();
    }

    /// <summary>
    /// Clears the durable compensation handle only after the external system has
    /// confirmed release. The reservation's terminal status remains Cancelled.
    /// </summary>
    public void MarkLateExternalReservationReleased()
    {
        if (Status != ReservationStatus.Cancelled || string.IsNullOrWhiteSpace(ExternalReservationId))
        {
            throw new InvalidOperationException(
                $"Reservation {Id} has no pending late external reservation to complete.");
        }

        ExternalReservationId = string.Empty;
        Touch();
    }

    public bool TryMarkCancellationRelease(string externalReservationId, string reason)
    {
        if (Status is not (ReservationStatus.Pending or ReservationStatus.Timeout))
        {
            return false;
        }

        ExternalReservationId = Customer.Required(externalReservationId, nameof(externalReservationId));
        FailureReason = Customer.Optional(reason);
        Status = ReservationStatus.PendingRelease;
        Touch();
        return true;
    }

    public void MarkReleased()
    {
        Status = ReservationStatus.Released;
        Touch();
    }

    public void MarkReleaseFailed(string reason)
    {
        Status = ReservationStatus.ReleaseFailed;
        FailureReason = Customer.Optional(reason);
        Touch();
    }

    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}

public sealed class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? UserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string EntityType { get; set; } = string.Empty;

    public Guid EntityId { get; set; }

    public string Details { get; set; } = string.Empty;

    public string RequestId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OutboxEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Type { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? PublishedAt { get; set; }
}
