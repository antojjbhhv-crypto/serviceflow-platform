using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Application.Abstractions.Persistence;
using ServiceFlow.Application.Operations.Contracts;
using ServiceFlow.Domain.Operations;

namespace ServiceFlow.Application.Operations;

public sealed class OperationsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IOperationsRepository _repository;
    private readonly ITransactionRunner _transactions;
    private readonly ICurrentUser _currentUser;
    private readonly IInventoryClient _inventory;
    private readonly SchedulingOptions _scheduling;

    public OperationsService(
        IOperationsRepository repository,
        ITransactionRunner transactions,
        ICurrentUser currentUser,
        IInventoryClient inventory,
        SchedulingOptions? scheduling = null)
    {
        _repository = repository;
        _transactions = transactions;
        _currentUser = currentUser;
        _inventory = inventory;
        _scheduling = scheduling ?? new SchedulingOptions();
    }

    public async Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var customers = await _repository.GetCustomersAsync(
            search,
            Math.Max(0, (page - 1) * pageSize),
            Math.Clamp(pageSize, 1, 100),
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);

        return customers.Select(customer => Map(customer)).ToList();
    }

    public async Task<CustomerDto> GetCustomerAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customer = await _repository.GetCustomerAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Customer was not found.");

        await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

        return Map(customer);
    }

    public async Task<IReadOnlyList<ContactDto>> GetContactsAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var customer = await _repository.GetCustomerAsync(customerId, cancellationToken)
            ?? throw new KeyNotFoundException("Customer was not found.");

        await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

        var contacts = await _repository.GetContactsAsync(customerId, cancellationToken);
        return contacts.Select(contact => Map(contact)).ToList();
    }

    public async Task<CustomerDto> CreateCustomerAsync(
        CreateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var branchId = await _repository.GetUserBranchAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("The current user has no home branch.");
        await EnsureBranchAccessAsync(branchId, cancellationToken);

        return await ExecuteAsync(
            "customer.created",
            "Customer",
            null,
            async () =>
            {
                var customer = Customer.Create(
                    branchId,
                    request.Name,
                    request.ContactPerson,
                    request.Phone,
                    request.Email,
                    request.Address);

                await _repository.AddCustomerAsync(customer, cancellationToken);
                await AuditAsync("customer.created", "Customer", customer.Id, customer.Name, cancellationToken);
                await EmitAsync("CustomerCreated", new { customerId = customer.Id, customer.Name }, cancellationToken);
                return Map(customer);
            },
            cancellationToken);
    }

    public async Task<ContactDto> CreateContactAsync(
        Guid customerId,
        CreateContactRequest request,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();

        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            throw new ArgumentException("Full name is required.", nameof(request));
        }

        return await ExecuteAsync(
            "contact.created",
            "CustomerContact",
            null,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(customerId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Archived customer is immutable.");
                }

                if (request.IsPrimary)
                {
                    await _repository.ClearPrimaryContactsAsync(customer.Id, null, cancellationToken);
                }

                var contact = new CustomerContact(
                    Guid.NewGuid(),
                    customer.Id,
                    request.FullName.Trim(),
                    request.Email ?? string.Empty,
                    request.Phone ?? string.Empty,
                    request.Position ?? string.Empty,
                    request.IsPrimary);

                await _repository.AddContactAsync(contact, cancellationToken);
                await AuditAsync("contact.created", "CustomerContact", contact.Id, PiiMasker.MaskName(contact.FullName), cancellationToken);
                return Map(contact);
            },
            cancellationToken);
    }

    public async Task<ContactDto> SetPrimaryContactAsync(
        Guid customerId,
        Guid contactId,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();

        return await ExecuteAsync(
            "contact.primary_set",
            "CustomerContact",
            contactId,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(customerId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Archived customer is immutable.");
                }

                var contact = await _repository.GetContactAsync(customerId, contactId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer contact was not found.");

                if (!contact.IsActive)
                {
                    throw new InvalidOperationException("Inactive contact cannot be primary.");
                }

                await _repository.ClearPrimaryContactsAsync(customerId, contactId, cancellationToken);
                contact.MakePrimary();
                await AuditAsync("contact.primary_set", "CustomerContact", contactId, PiiMasker.MaskName(contact.FullName), cancellationToken);
                await EmitAsync(
                    "CustomerPrimaryContactChanged",
                    new { customerId, contactId },
                    cancellationToken);
                return Map(contact);
            },
            cancellationToken);
    }

    public async Task<ContactDto> DeactivateContactAsync(
        Guid customerId,
        Guid contactId,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();

        return await ExecuteAsync(
            "contact.deactivated",
            "CustomerContact",
            contactId,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(customerId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Archived customer is immutable.");
                }

                var contact = await _repository.GetContactAsync(customerId, contactId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer contact was not found.");

                if (!contact.IsActive)
                {
                    throw new InvalidOperationException("Contact is already inactive.");
                }

                contact.Deactivate();
                await AuditAsync("contact.deactivated", "CustomerContact", contactId, PiiMasker.MaskName(contact.FullName), cancellationToken);
                await EmitAsync(
                    "CustomerContactDeactivated",
                    new { customerId, contactId },
                    cancellationToken);
                return Map(contact);
            },
            cancellationToken);
    }

    public async Task<CustomerDto> UpdateCustomerAsync(
        Guid id,
        UpdateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteAsync(
            "customer.updated",
            "Customer",
            id,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Archived customer is immutable.");
                }

                if (request.BranchId is { } requestedBranchId && requestedBranchId != customer.BranchId)
                {
                    throw new InvalidOperationException("Customer branch is immutable in G5 v1.");
                }

                customer.Update(
                    request.Name,
                    request.ContactPerson,
                    request.Phone,
                    request.Email,
                    request.Address);
                await AuditAsync("customer.updated", "Customer", id, customer.Name, cancellationToken);
                await EmitAsync(
                    "CustomerUpdated",
                    new { customerId = id, customer.Name },
                    cancellationToken);
                return Map(customer);
            },
            cancellationToken);
    }

    public async Task<CustomerDto> DeactivateCustomerAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "customer.deactivated",
            "Customer",
            id,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);
                var statusBefore = ToApiStatus(customer.Status);
                customer.Deactivate();
                var statusAfter = ToApiStatus(customer.Status);
                await AuditStatusTransitionAsync(
                    "customer.deactivated",
                    "Customer",
                    id,
                    statusBefore,
                    statusAfter,
                    normalizedReason,
                    cancellationToken);
                await EmitAsync(
                    "CustomerDeactivated",
                    new { customerId = id, status = statusAfter },
                    cancellationToken);
                return Map(customer);
            },
            cancellationToken);
    }

    public async Task<CustomerDto> ReactivateCustomerAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "customer.activated",
            "Customer",
            id,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);
                var statusBefore = ToApiStatus(customer.Status);
                customer.Activate();
                var statusAfter = ToApiStatus(customer.Status);
                await AuditStatusTransitionAsync(
                    "customer.activated",
                    "Customer",
                    id,
                    statusBefore,
                    statusAfter,
                    normalizedReason,
                    cancellationToken);
                await EmitAsync(
                    "CustomerReactivated",
                    new { customerId = id, status = statusAfter },
                    cancellationToken);
                return Map(customer);
            },
            cancellationToken);
    }

    public async Task<CustomerDto> ArchiveCustomerAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "customer.archived",
            "Customer",
            id,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Customer is already archived.");
                }

                if (customer.Status != CustomerStatus.Inactive)
                {
                    throw new InvalidOperationException("Only inactive customer can be archived.");
                }

                await _repository.LockCustomerAssetsAsync(id, cancellationToken);

                if (await _repository.HasActiveCustomerWorkAsync(id, cancellationToken))
                {
                    throw new InvalidOperationException("Customer has active service requests or work orders.");
                }

                if (await _repository.HasNonRetiredCustomerAssetsAsync(id, cancellationToken))
                {
                    throw new InvalidOperationException("Customer has assets that are not retired.");
                }

                var statusBefore = ToApiStatus(customer.Status);
                customer.Archive(userId, normalizedReason, DateTimeOffset.UtcNow);
                await AuditStatusTransitionAsync(
                    "customer.archived",
                    "Customer",
                    id,
                    statusBefore,
                    ToApiStatus(customer.Status),
                    normalizedReason,
                    cancellationToken);
                await EmitAsync(
                    "CustomerArchived",
                    new { customerId = id, archiveReason = normalizedReason },
                    cancellationToken);
                return Map(customer);
            },
            cancellationToken);
    }

    public async Task<CustomerDto> AnonymizeCustomerAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "customer.anonymized",
            "Customer",
            id,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (!customer.IsArchived)
                {
                    throw new InvalidOperationException("Only archived customer can be anonymized.");
                }

                if (customer.IsAnonymized)
                {
                    throw new InvalidOperationException("Customer is already anonymized.");
                }

                var contacts = await _repository.GetContactsAsync(id, cancellationToken);
                foreach (var contact in contacts)
                {
                    contact.Anonymize();
                }

                var anonymizedAt = DateTimeOffset.UtcNow;
                customer.Anonymize(userId, anonymizedAt);
                await AuditAsync(
                    "customer.anonymized",
                    "Customer",
                    id,
                    JsonSerializer.Serialize(
                        new
                        {
                            reason = normalizedReason,
                            anonymized_at = anonymizedAt,
                            contacts_anonymized = contacts.Count
                        },
                        JsonOptions),
                    cancellationToken);
                await EmitAsync("CustomerAnonymized", new { customerId = id }, cancellationToken);
                return Map(customer);
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<AssetDto>> GetAssetsAsync(
        Guid? customerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var assets = await _repository.GetAssetsAsync(
            customerId,
            Math.Max(0, (page - 1) * pageSize),
            Math.Clamp(pageSize, 1, 100),
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);

        return assets.Select(asset => Map(asset)).ToList();
    }

    public async Task<AssetDto> CreateAssetAsync(
        CreateAssetRequest request,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();

        var targetModelId = request.EquipmentModelId == Guid.Empty ? null : request.EquipmentModelId;

        return await ExecuteAsync(
            "asset.created",
            "Asset",
            null,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(request.CustomerId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Archived customer cannot register new assets.");
                }

                if (customer.Status != CustomerStatus.Active)
                {
                    throw new InvalidOperationException("Inactive customer cannot register new assets.");
                }

                if (targetModelId is { } modelId)
                {
                    // G3 rev3 §7.2: registration locks the target model only; category rows are
                    // read in the same transaction without taking category locks.
                    var model = await _repository.LockEquipmentModelAsync(modelId, cancellationToken)
                        ?? throw new KeyNotFoundException("Equipment model was not found.");

                    if (!model.IsActive)
                    {
                        throw new InvalidOperationException("Equipment model is inactive.");
                    }

                    if (!await _repository.IsCategoryChainActiveAsync(model.CategoryId, cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "Equipment model category or one of its ancestors is inactive.");
                    }
                }

                var asset = Asset.Create(
                    customer.Id,
                    targetModelId,
                    request.Name,
                    request.Manufacturer,
                    request.ModelName,
                    request.SerialNumber,
                    request.PurchasedOn,
                    request.WarrantyUntil,
                    request.Location,
                    request.Specifications);

                await _repository.AddAssetAsync(asset, cancellationToken);
                await AuditAsync("asset.created", "Asset", asset.Id, asset.SerialNumber, cancellationToken);
                await EmitAsync("AssetRegistered", new { assetId = asset.Id, asset.SerialNumber }, cancellationToken);
                return Map(asset, customer.Name);
            },
            cancellationToken);
    }

    public async Task<AssetDto> GetAssetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var asset = await _repository.GetAssetAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Asset was not found.");

        await EnsureBranchAccessAsync(asset.Customer?.BranchId ?? Guid.Empty, cancellationToken);

        return Map(asset);
    }

    public async Task<AssetDto> UpdateAssetAsync(
        Guid id,
        UpdateAssetRequest request,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();

        return await ExecuteAsync(
            "asset.updated",
            "Asset",
            id,
            async () =>
            {
                var asset = await _repository.LockAssetAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Asset was not found.");
                await EnsureCustomerBranchAccessAsync(asset.CustomerId, cancellationToken);

                if (asset.IsArchived)
                {
                    throw new InvalidOperationException("Archived asset is immutable.");
                }

                var targetModelId = request.EquipmentModelId == Guid.Empty ? null : request.EquipmentModelId;

                if (targetModelId != asset.EquipmentModelId && targetModelId is { } modelId)
                {
                    var model = await _repository.LockEquipmentModelAsync(modelId, cancellationToken)
                        ?? throw new KeyNotFoundException("Equipment model was not found.");

                    if (!model.IsActive)
                    {
                        throw new InvalidOperationException("Equipment model is inactive.");
                    }

                    if (!await _repository.IsCategoryChainActiveAsync(model.CategoryId, cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "Equipment model category or one of its ancestors is inactive.");
                    }
                }

                var customerName = await GetCustomerNameAsync(asset.CustomerId, cancellationToken);
                asset.Update(
                    targetModelId,
                    request.Name,
                    request.Manufacturer,
                    request.ModelName,
                    request.SerialNumber,
                    request.PurchasedOn,
                    request.WarrantyUntil,
                    request.Location,
                    request.Specifications,
                    request.InventoryNumber);
                await AuditAsync("asset.updated", "Asset", id, asset.SerialNumber, cancellationToken);
                await EmitAsync(
                    "AssetUpdated",
                    new { assetId = id, serialNumber = asset.SerialNumber },
                    cancellationToken);
                return Map(asset, customerName);
            },
            cancellationToken);
    }

    public async Task<AssetDto> MarkAssetOutOfServiceAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "asset.out_of_service",
            "Asset",
            id,
            async () =>
            {
                var asset = await _repository.LockAssetAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Asset was not found.");
                await EnsureCustomerBranchAccessAsync(asset.CustomerId, cancellationToken);
                var customerName = await GetCustomerNameAsync(asset.CustomerId, cancellationToken);
                var statusBefore = ToApiStatus(asset.Status);
                asset.MarkOutOfService();
                var statusAfter = ToApiStatus(asset.Status);
                await AuditStatusTransitionAsync(
                    "asset.out_of_service",
                    "Asset",
                    id,
                    statusBefore,
                    statusAfter,
                    normalizedReason,
                    cancellationToken);
                await EmitAsync(
                    "AssetMarkedOutOfService",
                    new { assetId = id, status = statusAfter },
                    cancellationToken);
                return Map(asset, customerName);
            },
            cancellationToken);
    }

    public async Task<AssetDto> ReturnAssetToServiceAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "asset.returned_to_service",
            "Asset",
            id,
            async () =>
            {
                var asset = await _repository.LockAssetAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Asset was not found.");
                await EnsureCustomerBranchAccessAsync(asset.CustomerId, cancellationToken);
                var customerName = await GetCustomerNameAsync(asset.CustomerId, cancellationToken);
                var statusBefore = ToApiStatus(asset.Status);
                asset.ReturnToService();
                var statusAfter = ToApiStatus(asset.Status);
                await AuditStatusTransitionAsync(
                    "asset.returned_to_service",
                    "Asset",
                    id,
                    statusBefore,
                    statusAfter,
                    normalizedReason,
                    cancellationToken);
                await EmitAsync(
                    "AssetReturnedToService",
                    new { assetId = id, status = statusAfter },
                    cancellationToken);
                return Map(asset, customerName);
            },
            cancellationToken);
    }

    public async Task<AssetDto> RetireAssetAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        _ = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "asset.retired",
            "Asset",
            id,
            async () =>
            {
                var asset = await _repository.LockAssetAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Asset was not found.");
                await EnsureCustomerBranchAccessAsync(asset.CustomerId, cancellationToken);
                var customerName = await GetCustomerNameAsync(asset.CustomerId, cancellationToken);

                if (asset.IsArchived)
                {
                    throw new InvalidOperationException("Archived asset is immutable.");
                }

                if (await _repository.HasActiveAssetWorkAsync(id, cancellationToken))
                {
                    throw new InvalidOperationException("Asset has active service requests or work orders.");
                }

                var statusBefore = ToApiStatus(asset.Status);
                asset.Retire();
                var statusAfter = ToApiStatus(asset.Status);
                await AuditStatusTransitionAsync(
                    "asset.retired",
                    "Asset",
                    id,
                    statusBefore,
                    statusAfter,
                    normalizedReason,
                    cancellationToken);
                await EmitAsync(
                    "AssetRetired",
                    new { assetId = id, status = statusAfter },
                    cancellationToken);
                return Map(asset, customerName);
            },
            cancellationToken);
    }

    public async Task<AssetDto> ArchiveAssetAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "asset.archived",
            "Asset",
            id,
            async () =>
            {
                var asset = await _repository.LockAssetAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Asset was not found.");
                await EnsureCustomerBranchAccessAsync(asset.CustomerId, cancellationToken);

                if (asset.IsArchived)
                {
                    throw new InvalidOperationException("Asset is already archived.");
                }

                if (asset.Status != AssetStatus.Retired)
                {
                    throw new InvalidOperationException("Only retired asset can be archived.");
                }

                if (await _repository.HasActiveAssetWorkAsync(id, cancellationToken))
                {
                    throw new InvalidOperationException("Asset has active service requests or work orders.");
                }

                var customerName = await GetCustomerNameAsync(asset.CustomerId, cancellationToken);
                var statusBefore = ToApiStatus(asset.Status);
                asset.Archive(userId, normalizedReason, DateTimeOffset.UtcNow);
                await AuditStatusTransitionAsync(
                    "asset.archived",
                    "Asset",
                    id,
                    statusBefore,
                    ToApiStatus(asset.Status),
                    normalizedReason,
                    cancellationToken);
                await EmitAsync(
                    "AssetArchived",
                    new { assetId = id, archiveReason = normalizedReason },
                    cancellationToken);
                return Map(asset, customerName);
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<ServiceRequestDto>> GetServiceRequestsAsync(
        string? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var requests = await _repository.GetServiceRequestsAsync(
            status,
            search,
            Math.Max(0, (page - 1) * pageSize),
            Math.Clamp(pageSize, 1, 100),
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);

        return requests.Select(request => Map(request)).ToList();
    }

    public async Task<ServiceRequestDto> CreateServiceRequestAsync(
        CreateServiceRequestRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();

        return await ExecuteAsync(
            "request.created",
            "ServiceRequest",
            null,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(request.CustomerId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);
                var asset = await _repository.LockAssetAsync(request.AssetId, cancellationToken)
                    ?? throw new KeyNotFoundException("Asset was not found.");

                if (asset.CustomerId != customer.Id)
                {
                    throw new InvalidOperationException("The asset does not belong to the selected customer.");
                }

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Archived customer cannot create new service requests.");
                }

                if (customer.Status != CustomerStatus.Active)
                {
                    throw new InvalidOperationException("Inactive customer cannot create new service requests.");
                }

                if (asset.IsArchived)
                {
                    throw new InvalidOperationException("Archived asset cannot receive new service requests.");
                }

                if (asset.Status == AssetStatus.Retired)
                {
                    throw new InvalidOperationException("Retired asset cannot receive new service requests.");
                }

                if (request.CustomerContactId is { } customerContactId && customerContactId != Guid.Empty)
                {
                    var contact = await _repository.GetContactAsync(customer.Id, customerContactId, cancellationToken)
                        ?? throw new KeyNotFoundException("Customer contact was not found.");

                    if (!contact.IsActive)
                    {
                        throw new InvalidOperationException("Inactive contact cannot be used for a new service request.");
                    }
                }

                var entity = ServiceRequest.Create(
                    "pending",
                    customer.Id,
                    asset.Id,
                    customer.BranchId,
                    request.Description,
                    request.Priority,
                    userId,
                    request.CustomerContactId);
                var number = await AllocateBusinessNumberAsync("SR", cancellationToken);
                entity.SetNumber(number);
                await _repository.AddServiceRequestAsync(entity, cancellationToken);
                await AuditAsync("request.created", "ServiceRequest", entity.Id, number, cancellationToken);
                await EmitAsync("ServiceRequestCreated", new { requestId = entity.Id, number }, cancellationToken);
                return Map(entity, customer.Name, asset.Name);
            },
            cancellationToken);
    }

    public Task<ServiceRequestDto> TriageServiceRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionRequestAsync(
            id,
            "request.triaged",
            request => request.Triage(RequireUser()),
            cancellationToken);

    public async Task<ServiceRequestDto> AcceptServiceRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteAsync(
            "request.accepted",
            "ServiceRequest",
            id,
            async () =>
            {
                var request = await _repository.LockServiceRequestAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, cancellationToken);

                if (!await _repository.HasAssignedActiveWorkOrderAsync(id, cancellationToken))
                {
                    throw new InvalidOperationException(
                        "Service request can be accepted only with an active work order that has an assigned technician; " +
                        "use the work order creation flow.");
                }

                request.Accept();
                await AuditAsync("request.accepted", "ServiceRequest", id, request.Number, cancellationToken);
                await EmitAsync(
                    "ServiceRequestStatusChanged",
                    new { requestId = id, status = request.Status.ToString() },
                    cancellationToken);
                return Map(request);
            },
            cancellationToken);
    }

    public async Task<ServiceRequestDto> RejectServiceRequestAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "request.rejected",
            "ServiceRequest",
            id,
            async () =>
            {
                var request = await _repository.LockServiceRequestAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, cancellationToken);

                request.Reject();
                await AuditAsync(
                    "request.rejected",
                    "ServiceRequest",
                    id,
                    JsonSerializer.Serialize(new { reason = normalizedReason }, JsonOptions),
                    cancellationToken);
                await EmitAsync(
                    "ServiceRequestStatusChanged",
                    new { requestId = id, status = request.Status.ToString() },
                    cancellationToken);
                return Map(request);
            },
            cancellationToken);
    }

    public Task<ServiceRequestDto> StartServiceRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionRequestAsync(id, "request.started", request => request.Start(), cancellationToken);

    public Task<ServiceRequestDto> ResolveServiceRequestAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionRequestAsync(id, "request.resolved", request => request.Resolve(), cancellationToken);

    public async Task<ServiceRequestDto> CloseServiceRequestAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "request.closed",
            "ServiceRequest",
            id,
            async () =>
            {
                var request = await _repository.LockServiceRequestAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, cancellationToken);

                request.Close(normalizedReason);
                await AuditAsync(
                    "request.closed",
                    "ServiceRequest",
                    id,
                    JsonSerializer.Serialize(new { reason = normalizedReason }, JsonOptions),
                    cancellationToken);
                await EmitAsync(
                    "ServiceRequestStatusChanged",
                    new { requestId = id, status = request.Status.ToString() },
                    cancellationToken);
                return Map(request);
            },
            cancellationToken);
    }

    public async Task<ServiceRequestDto> ReopenServiceRequestAsync(
        Guid id,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var normalizedReason = RequireReason(reason);

        return await ExecuteAsync(
            "request.reopened",
            "ServiceRequest",
            id,
            async () =>
            {
                var request = await _repository.LockServiceRequestAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, cancellationToken);

                request.Reopen(normalizedReason);
                await AuditAsync(
                    "request.reopened",
                    "ServiceRequest",
                    id,
                    JsonSerializer.Serialize(new { reason = normalizedReason }, JsonOptions),
                    cancellationToken);
                await EmitAsync(
                    "ServiceRequestStatusChanged",
                    new { requestId = id, status = request.Status.ToString() },
                    cancellationToken);
                return Map(request);
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<WorkOrderDto>> GetWorkOrdersAsync(
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var orders = await _repository.GetWorkOrdersAsync(
            status,
            Math.Max(0, (page - 1) * pageSize),
            Math.Clamp(pageSize, 1, 100),
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);

        return orders.Select(order => Map(order)).ToList();
    }

    public async Task<IReadOnlyList<TechnicianDto>> GetTechniciansAsync(
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var technicians = await _repository.GetTechniciansAsync(
            branchId,
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);

        return technicians
            .Select(item => new TechnicianDto(item.Id, item.DisplayName, item.BranchId))
            .ToList();
    }

    public async Task<WorkOrderDto> CreateWorkOrderAsync(
        CreateWorkOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.ServiceRequestId == Guid.Empty)
        {
            throw new ArgumentException("Service request id is required.", nameof(request));
        }

        if (request.TechnicianId == Guid.Empty)
        {
            throw new ArgumentException(
                "Technician id is required: work order creation, technician assignment and request acceptance are one atomic use case.",
                nameof(request));
        }

        var customerId = await _repository.GetServiceRequestCustomerIdAsync(
            request.ServiceRequestId,
            cancellationToken) ?? throw new KeyNotFoundException("Service request was not found.");

        return await ExecuteAsync(
            "workorder.created",
            "WorkOrder",
            null,
            async () =>
            {
                var customer = await _repository.LockCustomerAsync(customerId, cancellationToken)
                    ?? throw new KeyNotFoundException("Customer was not found.");
                await EnsureBranchAccessAsync(customer.BranchId, cancellationToken);

                if (customer.IsArchived)
                {
                    throw new InvalidOperationException("Archived customer cannot create work orders.");
                }

                var serviceRequest = await _repository.LockServiceRequestAsync(
                    request.ServiceRequestId,
                    cancellationToken) ?? throw new KeyNotFoundException("Service request was not found.");

                if (serviceRequest.CustomerId != customer.Id)
                {
                    throw new InvalidOperationException("The service request does not belong to the selected customer.");
                }

                if (serviceRequest.Status != ServiceRequestStatus.Triaged)
                {
                    throw new InvalidOperationException(
                        "A work order can be created only for a triaged request.");
                }

                if (await _repository.HasActiveWorkOrderAsync(serviceRequest.Id, cancellationToken))
                {
                    throw new InvalidOperationException("The service request already has an active work order.");
                }

                var asset = await _repository.LockAssetAsync(serviceRequest.AssetId, cancellationToken)
                    ?? throw new KeyNotFoundException("Asset was not found.");

                if (asset.CustomerId != customer.Id)
                {
                    throw new InvalidOperationException("The asset does not belong to the selected customer.");
                }

                if (asset.IsArchived)
                {
                    throw new InvalidOperationException("Archived asset cannot receive new work orders.");
                }

                if (asset.Status == AssetStatus.Retired)
                {
                    throw new InvalidOperationException("Retired asset cannot receive new work orders.");
                }

                var technician = await _repository.GetAvailableTechnicianAsync(
                    request.TechnicianId,
                    serviceRequest.BranchId,
                    cancellationToken)
                    ?? throw new InvalidOperationException(
                        "The selected technician does not exist, is not active, does not hold the Technician role " +
                        "or is not available in the request branch.");

                var entity = WorkOrder.Create("pending", serviceRequest.Id);
                entity.AssignTechnician(technician.Id, technician.DisplayName);
                serviceRequest.Accept();
                EnsureStatusPairAllowed(serviceRequest, entity);

                var number = await AllocateBusinessNumberAsync("WO", cancellationToken);
                entity.SetNumber(number);
                await _repository.AddWorkOrderAsync(entity, cancellationToken);
                await AuditAsync("workorder.created", "WorkOrder", entity.Id, number, cancellationToken);
                await AuditAsync(
                    "workorder.technician_assigned",
                    "WorkOrder",
                    entity.Id,
                    technician.Id.ToString(),
                    cancellationToken);
                await AuditAsync("request.accepted", "ServiceRequest", serviceRequest.Id, serviceRequest.Number, cancellationToken);
                await EmitAsync("WorkOrderCreated", new { workOrderId = entity.Id, number }, cancellationToken);
                await EmitAsync(
                    "TechnicianAssigned",
                    new { workOrderId = entity.Id, technicianId = technician.Id, technicianName = technician.DisplayName },
                    cancellationToken);
                await EmitAsync(
                    "ServiceRequestStatusChanged",
                    new { requestId = serviceRequest.Id, status = serviceRequest.Status.ToString() },
                    cancellationToken);
                return Map(entity, serviceRequest);
            },
            cancellationToken);
    }

    public Task<WorkOrderDto> StartDiagnosisAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(id, "workorder.diagnosis", order => order.StartDiagnosis(), cancellationToken);

    public Task<WorkOrderDto> CompleteDiagnosisAsync(
        Guid id,
        DiagnosisRequest request,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(
            id,
            "workorder.diagnosed",
            order => order.CompleteDiagnosis(request.Diagnosis, request.LaborCost, request.PartsCost),
            cancellationToken,
            static (serviceRequest, _) => serviceRequest.MarkWaitingForCustomer());

    public async Task<WorkOrderDto> CompleteDiagnosisFromProtocolAsync(
        Guid workOrderId,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "workorder.diagnosis.completed",
            "WorkOrder",
            workOrderId,
            async () =>
            {
                var requestId = await _repository.GetWorkOrderServiceRequestIdAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");

                // M2 12.4: fixed lock order ServiceRequest -> WorkOrder.
                var request = await _repository.LockServiceRequestAsync(requestId, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (order.Status != WorkOrderStatus.Diagnosis)
                {
                    throw new InvalidOperationException(
                        $"Diagnosis can only be completed while the work order is in Diagnosis (it is {order.Status}).");
                }

                var finalDiagnostic = await _repository.GetFinalDiagnosticAsync(workOrderId, cancellationToken)
                    ?? throw new InvalidOperationException(
                        "CompleteDiagnosis requires a final diagnostic protocol.");
                var estimates = await _repository.GetEstimatesAsync(workOrderId, cancellationToken);
                var latest = estimates.Count > 0 ? estimates[0] : null;
                if (latest is null || latest.Status != EstimateStatus.PendingApproval)
                {
                    throw new InvalidOperationException(
                        "CompleteDiagnosis requires the latest estimate version in PendingApproval.");
                }

                var requestStatusBefore = request.Status;
                order.CompleteDiagnosis(finalDiagnostic.Conclusion);
                request.MarkWaitingForCustomer();
                EnsureStatusPairAllowed(request, order);

                await AuditAsync(
                    "workorder.diagnosis.completed",
                    "WorkOrder",
                    order.Id,
                    $"diagnosticId={finalDiagnostic.Id}; estimateId={latest.Id}; version={latest.Version}",
                    cancellationToken);
                await EmitAsync(
                    "DiagnosisCompleted",
                    new { workOrderId = order.Id, diagnosticId = finalDiagnostic.Id, estimateId = latest.Id, version = latest.Version },
                    cancellationToken);
                await EmitAsync(
                    "WorkOrderStatusChanged",
                    new { workOrderId = order.Id, status = order.Status.ToString() },
                    cancellationToken);

                if (request.Status != requestStatusBefore)
                {
                    await AuditAsync(
                        "request.status_synced",
                        "ServiceRequest",
                        request.Id,
                        $"{requestStatusBefore}->{request.Status}; workOrderId={order.Id}; action=workorder.diagnosis.completed",
                        cancellationToken);
                    await EmitAsync(
                        "ServiceRequestStatusChanged",
                        new { requestId = request.Id, status = request.Status.ToString() },
                        cancellationToken);
                }

                return Map(order, request);
            },
            cancellationToken);

    public Task<WorkOrderDto> ApproveEstimateAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(
            id,
            "workorder.estimate.approved",
            order => order.ApproveEstimate(),
            cancellationToken,
            static (serviceRequest, order) => serviceRequest.MarkEstimateApproved(order.StartedAt is not null));

    public Task<WorkOrderDto> RejectEstimateAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(
            id,
            "workorder.estimate.rejected",
            order => order.RejectEstimate(),
            cancellationToken,
            static (serviceRequest, _) => serviceRequest.CloseWithoutResolution(null),
            afterTransition: (order, token) => order.Status == WorkOrderStatus.Rejected
                ? CancelOpenRepairTasksForWorkOrderAsync(order, "WORK_ORDER_REJECTED", token)
                : Task.CompletedTask);

    private static readonly string[] StaffRoles =
    {
        "Administrator",
        "Dispatcher",
        "Technician",
        "WarehouseManager",
        "Manager"
    };

    public Guid? CurrentUserId => _currentUser.UserId;

    public bool IsStaff => _currentUser.Roles.Any(role => StaffRoles.Contains(role));

    public bool IsCustomerOnly => !IsStaff && _currentUser.Roles.Contains("Customer");

    private async Task<IReadOnlyList<Guid>?> GetStaffBranchScopeAsync(CancellationToken cancellationToken)
    {
        if (!IsStaff || _currentUser.Roles.Contains("Administrator"))
        {
            return null;
        }

        var userId = _currentUser.UserId;
        if (userId is null)
        {
            return Array.Empty<Guid>();
        }

        return await _repository.GetAccessibleBranchIdsAsync(userId.Value, cancellationToken);
    }

    private async Task EnsureBranchAccessAsync(Guid branchId, CancellationToken cancellationToken)
    {
        var scope = await GetStaffBranchScopeAsync(cancellationToken);

        if (scope is not null && !scope.Contains(branchId))
        {
            throw new ForbiddenOperationException(
                "The resource belongs to a branch outside the current user's branch scope.");
        }
    }

    private async Task EnsureWorkOrderBranchAccessAsync(Guid workOrderId, CancellationToken cancellationToken)
    {
        var scope = await GetStaffBranchScopeAsync(cancellationToken);

        if (scope is null)
        {
            return;
        }

        var branchId = await _repository.GetWorkOrderBranchIdAsync(workOrderId, cancellationToken);

        if (branchId is { } value && !scope.Contains(value))
        {
            throw new ForbiddenOperationException(
                "The work order belongs to a branch outside the current user's branch scope.");
        }
    }

    private async Task EnsureCustomerBranchAccessAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var scope = await GetStaffBranchScopeAsync(cancellationToken);

        if (scope is null)
        {
            return;
        }

        var customer = await _repository.GetCustomerAsync(customerId, cancellationToken);

        if (customer is not null && !scope.Contains(customer.BranchId))
        {
            throw new ForbiddenOperationException(
                "The resource belongs to a branch outside the current user's branch scope.");
        }
    }

    public async Task<Guid?> GetWorkOrderCustomerIdAsync(Guid workOrderId, CancellationToken cancellationToken = default)
    {
        var order = await _repository.GetWorkOrderAsync(workOrderId, cancellationToken);
        return order?.ServiceRequest?.CustomerId;
    }

    public Task<bool> IsCustomerAccountMemberAsync(Guid customerId, Guid userId, CancellationToken cancellationToken = default) =>
        _repository.HasCustomerMembershipAsync(customerId, userId, cancellationToken);

    public async Task<IReadOnlyList<EstimateDto>> GetEstimatesAsync(
        Guid workOrderId,
        CancellationToken cancellationToken = default)
    {
        await EnsureCanReadWorkOrderEstimatesAsync(workOrderId, cancellationToken);
        var estimates = await _repository.GetEstimatesAsync(workOrderId, cancellationToken);
        return estimates.Select(Map).ToList();
    }

    private async Task EnsureCanReadWorkOrderEstimatesAsync(Guid workOrderId, CancellationToken cancellationToken)
    {
        if (!IsCustomerOnly)
        {
            await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);
            return;
        }

        var customerId = await GetWorkOrderCustomerIdAsync(workOrderId, cancellationToken);
        var userId = _currentUser.UserId;
        if (customerId is null || userId is null ||
            !await _repository.HasCustomerMembershipAsync(customerId.Value, userId.Value, cancellationToken))
        {
            throw new ForbiddenOperationException("Estimate is not available to this customer account.");
        }
    }

    public async Task<EstimateDto> GetLatestEstimateAsync(
        Guid workOrderId,
        CancellationToken cancellationToken = default)
    {
        await EnsureCanReadWorkOrderEstimatesAsync(workOrderId, cancellationToken);
        var estimates = await _repository.GetEstimatesAsync(workOrderId, cancellationToken);
        return estimates.Count == 0
            ? throw new KeyNotFoundException("Estimate was not found.")
            : Map(estimates[0]);
    }

    public async Task<EstimateDto> GetEstimateAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var estimate = await _repository.GetEstimateAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Estimate was not found.");
        await EnsureCanReadWorkOrderEstimatesAsync(estimate.WorkOrderId, cancellationToken);
        return Map(estimate);
    }

    /// <summary>
    /// G9 rev 1 (S4.5): a draft version carries a currency from the allowlist
    /// (default EUR), an optional tax rate (0..100, default 0) and an optional
    /// valid-until date (not in the past, at most 365 days ahead).
    /// </summary>
    public async Task<EstimateDto> CreateEstimateDraftAsync(
        Guid workOrderId,
        CreateEstimateDraftRequest? request = null,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.draft.created",
            "Estimate",
            null,
            async () =>
            {
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (order.Status is not (WorkOrderStatus.Diagnosis or WorkOrderStatus.AwaitingApproval))
                {
                    throw new InvalidOperationException(
                        $"Estimate draft can only be created in Diagnosis or AwaitingApproval (work order is {order.Status}).");
                }

                if (await _repository.HasApprovedEstimateAsync(workOrderId, cancellationToken))
                {
                    throw new InvalidOperationException("Approved estimate is immutable; new versions are not created (EST-11).");
                }

                var version = await _repository.GetNextEstimateVersionAsync(workOrderId, cancellationToken);
                var estimate = Estimate.CreateDraft(workOrderId, version, request?.Currency);
                var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
                if (request?.TaxRate is { } taxRate)
                {
                    estimate.SetTaxRate(taxRate);
                }

                if (request?.ValidUntil is { } validUntil)
                {
                    estimate.SetValidUntil(validUntil, today);
                }

                await _repository.AddEstimateAsync(estimate, cancellationToken);
                await AuditAsync(
                    "estimate.draft.created",
                    "Estimate",
                    estimate.Id,
                    $"workOrderId={workOrderId}; version={version}; currency={estimate.Currency}; taxRate={estimate.TaxRate.ToString("0.00", CultureInfo.InvariantCulture)}; validUntil={estimate.ValidUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "null"}",
                    cancellationToken);
                await EmitAsync(
                    "EstimateDraftCreated",
                    new { estimateId = estimate.Id, workOrderId, version, currency = estimate.Currency },
                    cancellationToken);
                return Map(estimate);
            },
            cancellationToken);

    /// <summary>
    /// G9 rev 1 (S4.5): SetEstimateTerms — changes tax_rate and valid_until of a
    /// DRAFT estimate version only; currency and totals stay fixed per version.
    /// </summary>
    public async Task<EstimateDto> SetEstimateTermsAsync(
        Guid estimateId,
        SetEstimateTermsRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.terms.updated",
            "Estimate",
            estimateId,
            async () =>
            {
                if (request is null)
                {
                    throw new ArgumentException("Request body is required.", nameof(request));
                }

                var estimate = await _repository.LockEstimateAsync(estimateId, cancellationToken)
                    ?? throw new KeyNotFoundException("Estimate was not found.");
                var order = await _repository.LockWorkOrderAsync(estimate.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(order.Id, cancellationToken);

                if (order.Status is not (WorkOrderStatus.Diagnosis or WorkOrderStatus.AwaitingApproval))
                {
                    throw new InvalidOperationException(
                        $"Estimate terms can only be changed in Diagnosis or AwaitingApproval (work order is {order.Status}).");
                }

                var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
                estimate.SetTaxRate(request.TaxRate);
                estimate.SetValidUntil(request.ValidUntil, today);
                await PersistEstimateTotalsAsync(estimate, cancellationToken);
                await AuditAsync(
                    "estimate.terms.updated",
                    "Estimate",
                    estimate.Id,
                    $"workOrderId={order.Id}; version={estimate.Version}; taxRate={estimate.TaxRate.ToString("0.00", CultureInfo.InvariantCulture)}; taxAmount={estimate.TaxAmount.ToString("0.00", CultureInfo.InvariantCulture)}; totalWithTax={estimate.TotalWithTax.ToString("0.00", CultureInfo.InvariantCulture)}; validUntil={estimate.ValidUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "null"}",
                    cancellationToken);
                return Map(estimate);
            },
            cancellationToken);

    public async Task<EstimateDto> AddEstimateItemAsync(
        Guid estimateId,
        AddEstimateItemRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.item.added",
            "Estimate",
            estimateId,
            async () =>
            {
                var estimate = await _repository.LockEstimateAsync(estimateId, cancellationToken)
                    ?? throw new KeyNotFoundException("Estimate was not found.");
                await EnsureWorkOrderBranchAccessAsync(estimate.WorkOrderId, cancellationToken);
                var kind = ParseEstimateItemKind(request.Kind);

                if (kind == EstimateItemKind.Part)
                {
                    if (request.PartId is not { } partId || partId == Guid.Empty)
                    {
                        throw new ArgumentException("PartId is required for a Part item.", nameof(request.PartId));
                    }

                    if (!await _repository.PartExistsAsync(partId, cancellationToken))
                    {
                        throw new KeyNotFoundException("Part was not found.");
                    }
                }
                else if (request.PartId is { } otherPartId && otherPartId != Guid.Empty)
                {
                    throw new ArgumentException("PartId is only allowed for Part items.", nameof(request.PartId));
                }

                var item = estimate.AddItem(
                    kind,
                    request.Description,
                    request.Quantity,
                    request.UnitPrice,
                    kind == EstimateItemKind.Part ? request.PartId : null);
                await _repository.AddEstimateItemAsync(item, cancellationToken);
                await PersistEstimateTotalsAsync(estimate, cancellationToken);
                await AuditAsync(
                    "estimate.item.added",
                    "Estimate",
                    estimate.Id,
                    $"itemId={item.Id}; kind={kind}; quantity={item.Quantity}; unitPrice={item.UnitPrice}; lineTotal={item.LineTotal}",
                    cancellationToken);
                await EmitAsync(
                    "EstimateItemAdded",
                    new { estimateId = estimate.Id, itemId = item.Id, version = estimate.Version },
                    cancellationToken);
                return Map(estimate);
            },
            cancellationToken);

    public async Task<EstimateDto> RemoveEstimateItemAsync(
        Guid estimateId,
        Guid itemId,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.item.removed",
            "Estimate",
            estimateId,
            async () =>
            {
                var estimate = await _repository.LockEstimateAsync(estimateId, cancellationToken)
                    ?? throw new KeyNotFoundException("Estimate was not found.");
                await EnsureWorkOrderBranchAccessAsync(estimate.WorkOrderId, cancellationToken);
                var removed = estimate.RemoveItem(itemId);
                await _repository.RemoveEstimateItemAsync(removed, cancellationToken);
                await PersistEstimateTotalsAsync(estimate, cancellationToken);
                await AuditAsync(
                    "estimate.item.removed",
                    "Estimate",
                    estimate.Id,
                    $"itemId={itemId}; total={estimate.Total}",
                    cancellationToken);
                await EmitAsync(
                    "EstimateItemRemoved",
                    new { estimateId = estimate.Id, itemId, version = estimate.Version },
                    cancellationToken);
                return Map(estimate);
            },
            cancellationToken);

    public async Task<EstimateDto> SubmitEstimateAsync(
        Guid estimateId,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.submitted",
            "Estimate",
            estimateId,
            async () =>
            {
                var estimate = await _repository.LockEstimateAsync(estimateId, cancellationToken)
                    ?? throw new KeyNotFoundException("Estimate was not found.");
                var order = await _repository.LockWorkOrderAsync(estimate.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                await EnsureWorkOrderBranchAccessAsync(order.Id, cancellationToken);

                if (order.Status is not (WorkOrderStatus.Diagnosis or WorkOrderStatus.AwaitingApproval))
                {
                    throw new InvalidOperationException(
                        $"Estimate can only be submitted in Diagnosis or AwaitingApproval (work order is {order.Status}).");
                }

                if (await _repository.HasApprovedEstimateAsync(order.Id, cancellationToken))
                {
                    throw new InvalidOperationException("Approved estimate is immutable; new versions are not created (EST-11).");
                }

                estimate.Submit();
                await AuditAsync(
                    "estimate.submitted",
                    "Estimate",
                    estimate.Id,
                    $"workOrderId={order.Id}; version={estimate.Version}; total={estimate.Total}; taxRate={estimate.TaxRate.ToString("0.00", CultureInfo.InvariantCulture)}; totalWithTax={estimate.TotalWithTax.ToString("0.00", CultureInfo.InvariantCulture)}; currency={estimate.Currency}; validUntil={estimate.ValidUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "null"}",
                    cancellationToken);
                if (order.ServiceRequest is { } linkedRequest)
                {
                    await NotifyCustomerAsync(
                        linkedRequest.CustomerId,
                        "estimate.submitted",
                        $"Estimate v{estimate.Version} awaits approval",
                        $"Work order {order.Number}: estimate v{estimate.Version} total {estimate.TotalWithTax} {estimate.Currency} is ready for your decision.",
                        "Estimate",
                        estimate.Id,
                        cancellationToken);
                }
                await EmitAsync(
                    "EstimateSubmitted",
                    new { estimateId = estimate.Id, workOrderId = order.Id, version = estimate.Version, total = estimate.Total, taxRate = estimate.TaxRate, taxAmount = estimate.TaxAmount, totalWithTax = estimate.TotalWithTax, currency = estimate.Currency, validUntil = estimate.ValidUntil },
                    cancellationToken);
                return Map(estimate);
            },
            cancellationToken);

    public async Task<EstimateDto> ApproveEstimateVersionAsync(
        Guid estimateId,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.approved",
            "Estimate",
            estimateId,
            async () =>
            {
                var estimate = await _repository.LockEstimateAsync(estimateId, cancellationToken)
                    ?? throw new KeyNotFoundException("Estimate was not found.");
                var order = await _repository.LockWorkOrderAsync(estimate.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                var request = await _repository.LockServiceRequestAsync(order.ServiceRequestId, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, cancellationToken);

                if (order.Status != WorkOrderStatus.AwaitingApproval)
                {
                    throw new InvalidOperationException(
                        $"Work order must be AwaitingApproval to approve an estimate (it is {order.Status}).");
                }

                if (await _repository.HasApprovedEstimateAsync(order.Id, cancellationToken))
                {
                    throw new InvalidOperationException("An approved estimate already exists for this work order (EST-03).");
                }

                await EnsureDecisionActorAsync(request.CustomerId, cancellationToken);
                var actor = RequireUser();
                estimate.Approve(actor, DateTimeOffset.UtcNow);
                order.ApplyApprovedEstimate(estimate.LaborTotal, estimate.PartsTotal, estimate.ExtraTotal);
                order.MarkEstimateDecisionApproved();
                request.MarkEstimateApproved(order.StartedAt is not null);
                EnsureStatusPairAllowed(request, order);

                await AuditAsync(
                    "estimate.approved",
                    "Estimate",
                    estimate.Id,
                    $"workOrderId={order.Id}; version={estimate.Version}; approvedBy={actor}; total={estimate.Total}; taxAmount={estimate.TaxAmount.ToString("0.00", CultureInfo.InvariantCulture)}; totalWithTax={estimate.TotalWithTax.ToString("0.00", CultureInfo.InvariantCulture)}; currency={estimate.Currency}; validUntil={estimate.ValidUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "null"}; approvedAt={DateTimeOffset.UtcNow:O}",
                    cancellationToken);
                await EmitAsync(
                    "EstimateApproved",
                    new { estimateId = estimate.Id, workOrderId = order.Id, version = estimate.Version, total = estimate.Total, taxAmount = estimate.TaxAmount, totalWithTax = estimate.TotalWithTax, currency = estimate.Currency, approvedBy = actor },
                    cancellationToken);
                await NotifyUserAsync(
                    order.TechnicianId,
                    "estimate.approved",
                    $"Estimate approved for {order.Number}",
                    $"Estimate v{estimate.Version} was approved. The work order is ready for scheduling.",
                    "WorkOrder",
                    order.Id,
                    cancellationToken);
                await EmitAsync(
                    "WorkOrderStatusChanged",
                    new { workOrderId = order.Id, status = order.Status.ToString() },
                    cancellationToken);
                return Map(estimate);
            },
            cancellationToken);

    public async Task<EstimateDto> RejectEstimateVersionAsync(
        Guid estimateId,
        RejectEstimateVersionRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.rejected",
            "Estimate",
            estimateId,
            async () =>
            {
                var estimate = await _repository.LockEstimateAsync(estimateId, cancellationToken)
                    ?? throw new KeyNotFoundException("Estimate was not found.");
                await EnsureWorkOrderBranchAccessAsync(estimate.WorkOrderId, cancellationToken);
                var customerId = await GetWorkOrderCustomerIdAsync(estimate.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                await EnsureDecisionActorAsync(customerId, cancellationToken);
                estimate.Reject(request.Reason);
                await AuditAsync(
                    "estimate.rejected",
                    "Estimate",
                    estimate.Id,
                    $"workOrderId={estimate.WorkOrderId}; version={estimate.Version}; reason={estimate.RejectionReason}",
                    cancellationToken);
                await EmitAsync(
                    "EstimateVersionRejected",
                    new { estimateId = estimate.Id, workOrderId = estimate.WorkOrderId, version = estimate.Version },
                    cancellationToken);
                if (await _repository.GetWorkOrderAsync(estimate.WorkOrderId, cancellationToken) is { } order)
                {
                    await NotifyUserAsync(
                        order.TechnicianId,
                        "estimate.rejected",
                        $"Estimate v{estimate.Version} rejected",
                        $"Estimate v{estimate.Version} was rejected: {estimate.RejectionReason}. A new version is required.",
                        "Estimate",
                        estimate.Id,
                        cancellationToken);
                }

                return Map(estimate);
            },
            cancellationToken);

    public async Task<EstimateDto> DeclineRepairAsync(
        Guid estimateId,
        DeclineRepairRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "estimate.repair_declined",
            "Estimate",
            estimateId,
            async () =>
            {
                var estimate = await _repository.LockEstimateAsync(estimateId, cancellationToken)
                    ?? throw new KeyNotFoundException("Estimate was not found.");
                var order = await _repository.LockWorkOrderAsync(estimate.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                var serviceRequest = await _repository.LockServiceRequestAsync(order.ServiceRequestId, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(serviceRequest.BranchId, cancellationToken);

                if (order.Status != WorkOrderStatus.AwaitingApproval)
                {
                    throw new InvalidOperationException(
                        $"Repair can only be declined while the work order is AwaitingApproval (it is {order.Status}).");
                }

                await EnsureDecisionActorAsync(serviceRequest.CustomerId, cancellationToken);
                estimate.Decline(request.Reason);
                order.MarkEstimateDecisionRejected();
                await CancelOpenRepairTasksForWorkOrderAsync(order, "WORK_ORDER_REJECTED", cancellationToken);
                serviceRequest.CloseForRepairDeclined(request.Reason);
                EnsureStatusPairAllowed(serviceRequest, order);

                await AuditAsync(
                    "estimate.repair_declined",
                    "Estimate",
                    estimate.Id,
                    $"workOrderId={order.Id}; version={estimate.Version}; reason={estimate.RejectionReason}",
                    cancellationToken);
                await EmitAsync(
                    "RepairDeclined",
                    new { estimateId = estimate.Id, workOrderId = order.Id, version = estimate.Version },
                    cancellationToken);
                await NotifyUserAsync(
                    order.TechnicianId,
                    "repair.declined",
                    $"Repair declined for {order.Number}",
                    $"The customer declined the repair: {estimate.RejectionReason}.",
                    "WorkOrder",
                    order.Id,
                    cancellationToken);
                await EmitAsync(
                    "WorkOrderStatusChanged",
                    new { workOrderId = order.Id, status = order.Status.ToString() },
                    cancellationToken);
                return Map(estimate);
            },
            cancellationToken);

    private async Task EnsureDecisionActorAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (!IsCustomerOnly)
        {
            return;
        }

        var userId = _currentUser.UserId;
        if (userId is null || !await _repository.HasCustomerMembershipAsync(customerId, userId.Value, cancellationToken))
        {
            throw new ForbiddenOperationException("Only the customer account of this work order may decide the estimate.");
        }
    }

    public async Task<IReadOnlyList<DiagnosticDto>> GetDiagnosticsAsync(
        Guid workOrderId,
        CancellationToken cancellationToken = default)
    {
        await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);
        var diagnostics = await _repository.GetDiagnosticsAsync(workOrderId, cancellationToken);
        return diagnostics.Select(Map).ToList();
    }

    public async Task<DiagnosticDto> GetDiagnosticAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var diagnostic = await _repository.GetDiagnosticAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Diagnostic was not found.");
        await EnsureWorkOrderBranchAccessAsync(diagnostic.WorkOrderId, cancellationToken);
        return Map(diagnostic);
    }

    public async Task<DiagnosticDto> AddDiagnosticAsync(
        Guid workOrderId,
        AddDiagnosticRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "workorder.diagnostic.added",
            "Diagnostic",
            null,
            async () =>
            {
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (order.Status != WorkOrderStatus.Diagnosis)
                {
                    throw new InvalidOperationException(
                        $"Diagnostic can only be added while the work order is in Diagnosis (it is {order.Status}).");
                }

                if (await _repository.HasFinalDiagnosticAsync(workOrderId, cancellationToken))
                {
                    throw new InvalidOperationException(
                        "Final diagnostic already exists for this work order; it is read-only (DG-03).");
                }

                var diagnostic = Diagnostic.Create(
                    workOrderId,
                    RequireUser(),
                    request.FaultCategory,
                    request.Conclusion,
                    request.Complexity,
                    request.EstimatedHours);
                await _repository.AddDiagnosticAsync(diagnostic, cancellationToken);
                await AuditAsync(
                    "diagnostic.added",
                    "Diagnostic",
                    diagnostic.Id,
                    $"workOrderId={workOrderId}; faultCategory={diagnostic.FaultCategory}",
                    cancellationToken);
                await EmitAsync(
                    "DiagnosticAdded",
                    new { diagnosticId = diagnostic.Id, workOrderId },
                    cancellationToken);
                return Map(diagnostic);
            },
            cancellationToken);

    public async Task<DiagnosticDto> FinalizeDiagnosticAsync(
        Guid diagnosticId,
        AddDiagnosticRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "workorder.diagnostic.finalized",
            "Diagnostic",
            diagnosticId,
            async () =>
            {
                var located = await _repository.GetDiagnosticAsync(diagnosticId, cancellationToken)
                    ?? throw new KeyNotFoundException("Diagnostic was not found.");
                var order = await _repository.LockWorkOrderAsync(located.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(located.WorkOrderId, cancellationToken);

                // Child mutation: the WorkOrder root is locked before the diagnostic row.
                var diagnostic = await _repository.LockDiagnosticAsync(diagnosticId, cancellationToken)
                    ?? throw new KeyNotFoundException("Diagnostic was not found.");
                if (diagnostic.WorkOrderId != order.Id)
                {
                    throw new InvalidOperationException("Diagnostic does not belong to the locked work order (DG-01).");
                }

                if (order.Status != WorkOrderStatus.Diagnosis)
                {
                    throw new InvalidOperationException(
                        $"Diagnostic can only be finalized while the work order is in Diagnosis (it is {order.Status}).");
                }

                if (await _repository.HasFinalDiagnosticAsync(diagnostic.WorkOrderId, cancellationToken))
                {
                    throw new InvalidOperationException(
                        "A final diagnostic already exists for this work order (DG-02).");
                }

                diagnostic.Finalize(request.FaultCategory, request.Conclusion, request.Complexity, request.EstimatedHours);
                await AuditAsync(
                    "diagnostic.finalized",
                    "Diagnostic",
                    diagnostic.Id,
                    $"workOrderId={diagnostic.WorkOrderId}; faultCategory={diagnostic.FaultCategory}",
                    cancellationToken);
                await EmitAsync(
                    "DiagnosticFinalized",
                    new { diagnosticId = diagnostic.Id, workOrderId = diagnostic.WorkOrderId },
                    cancellationToken);
                return Map(diagnostic);
            },
            cancellationToken);

    public async Task<IReadOnlyList<AppointmentDto>> GetAppointmentsAsync(
        Guid? workOrderId,
        CancellationToken cancellationToken = default)
    {
        if (workOrderId is { } requestedWorkOrderId && requestedWorkOrderId != Guid.Empty)
        {
            await EnsureWorkOrderBranchAccessAsync(requestedWorkOrderId, cancellationToken);
        }

        var appointments = await _repository.GetAppointmentsAsync(
            workOrderId,
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);
        return appointments.Select(Map).ToList();
    }

    public async Task<AppointmentDto> GetAppointmentAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var appointment = await _repository.GetAppointmentAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Appointment was not found.");
        await EnsureWorkOrderBranchAccessAsync(appointment.WorkOrderId, cancellationToken);
        return Map(appointment);
    }

    public async Task<AppointmentDto> CreateAppointmentAsync(
        Guid workOrderId,
        CreateAppointmentRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "appointment.created",
            "Appointment",
            null,
            async () =>
            {
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (order.Status is WorkOrderStatus.Delivered or WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected)
                {
                    throw new InvalidOperationException(
                        $"Appointment cannot be created for a work order in status {order.Status}.");
                }

                if (order.TechnicianId is null)
                {
                    throw new InvalidOperationException("Work order has no assigned technician.");
                }

                if (request.TechnicianId != order.TechnicianId)
                {
                    throw new InvalidOperationException(
                        "Appointment technician must match the technician assigned to the work order.");
                }

                var workOrderBranchId = order.ServiceRequest?.BranchId
                    ?? await _repository.GetWorkOrderBranchIdAsync(workOrderId, cancellationToken)
                    ?? throw new InvalidOperationException("Work order branch was not found.");
                var technicianBranches = await _repository.GetAccessibleBranchIdsAsync(
                    request.TechnicianId,
                    cancellationToken);
                if (!technicianBranches.Contains(workOrderBranchId))
                {
                    throw new InvalidOperationException(
                        "Technician has no branch access to the work order branch (G8).");
                }

                await _repository.LockTechnicianScheduleAsync(request.TechnicianId, cancellationToken);

                var spacing = _scheduling.Spacing;
                if (await _repository.HasOverlappingAppointmentsAsync(
                        request.TechnicianId,
                        request.StartsAt - spacing,
                        request.EndsAt + spacing,
                        null,
                        cancellationToken))
                {
                    throw new InvalidOperationException(
                        "Technician already has an overlapping appointment or an insufficient buffer (XA-08/G8).");
                }

                var appointment = Appointment.Create(
                    workOrderId,
                    request.TechnicianId,
                    request.StartsAt,
                    request.EndsAt,
                    request.Note);
                await _repository.AddAppointmentAsync(appointment, cancellationToken);
                await AuditAsync(
                    "appointment.created",
                    "Appointment",
                    appointment.Id,
                    $"workOrderId={workOrderId}; technicianId={appointment.TechnicianId}; startsAt={appointment.StartsAt:O}; endsAt={appointment.EndsAt:O}",
                    cancellationToken);
                await EmitAsync(
                    "AppointmentCreated",
                    new { appointmentId = appointment.Id, workOrderId, technicianId = appointment.TechnicianId },
                    cancellationToken);
                return Map(appointment);
            },
            cancellationToken);

    public async Task<AppointmentDto> RescheduleAppointmentAsync(
        Guid appointmentId,
        RescheduleAppointmentRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "appointment.rescheduled",
            "Appointment",
            appointmentId,
            async () =>
            {
                // Fixed order: the WorkOrder root is locked before the appointment row.
                var located = await _repository.GetAppointmentAsync(appointmentId, cancellationToken)
                    ?? throw new KeyNotFoundException("Appointment was not found.");
                _ = await _repository.LockWorkOrderAsync(located.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                await EnsureWorkOrderBranchAccessAsync(located.WorkOrderId, cancellationToken);
                var appointment = await _repository.LockAppointmentAsync(appointmentId, cancellationToken)
                    ?? throw new KeyNotFoundException("Appointment was not found.");

                await _repository.LockTechnicianScheduleAsync(appointment.TechnicianId, cancellationToken);

                var spacing = _scheduling.Spacing;
                if (await _repository.HasOverlappingAppointmentsAsync(
                        appointment.TechnicianId,
                        request.StartsAt - spacing,
                        request.EndsAt + spacing,
                        appointment.Id,
                        cancellationToken))
                {
                    throw new InvalidOperationException(
                        "Technician already has an overlapping appointment or an insufficient buffer (XA-08/G8).");
                }

                appointment.Reschedule(request.StartsAt, request.EndsAt, request.Note);
                await AuditAsync(
                    "appointment.rescheduled",
                    "Appointment",
                    appointment.Id,
                    $"startsAt={appointment.StartsAt:O}; endsAt={appointment.EndsAt:O}",
                    cancellationToken);
                await EmitAsync(
                    "AppointmentRescheduled",
                    new { appointmentId = appointment.Id, workOrderId = appointment.WorkOrderId },
                    cancellationToken);
                return Map(appointment);
            },
            cancellationToken);

    public async Task<AppointmentDto> CancelAppointmentAsync(
        Guid appointmentId,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "appointment.cancelled",
            "Appointment",
            appointmentId,
            async () =>
            {
                var located = await _repository.GetAppointmentAsync(appointmentId, cancellationToken)
                    ?? throw new KeyNotFoundException("Appointment was not found.");
                _ = await _repository.LockWorkOrderAsync(located.WorkOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                await EnsureWorkOrderBranchAccessAsync(located.WorkOrderId, cancellationToken);
                var appointment = await _repository.LockAppointmentAsync(appointmentId, cancellationToken)
                    ?? throw new KeyNotFoundException("Appointment was not found.");

                appointment.Cancel();
                await AuditAsync(
                    "appointment.cancelled",
                    "Appointment",
                    appointment.Id,
                    $"workOrderId={appointment.WorkOrderId}",
                    cancellationToken);
                await EmitAsync(
                    "AppointmentCancelled",
                    new { appointmentId = appointment.Id, workOrderId = appointment.WorkOrderId },
                    cancellationToken);
                return Map(appointment);
            },
            cancellationToken);

    public async Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(
        bool? unreadOnly = null,
        int page = 1,
        int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        var notifications = await _repository.GetNotificationsAsync(
            userId,
            unreadOnly,
            Math.Max(0, (page - 1) * pageSize),
            Math.Clamp(pageSize, 1, 100),
            cancellationToken);
        return notifications.Select(Map).ToList();
    }

    public async Task<NotificationDto> MarkNotificationReadAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
        return await ExecuteAsync(
            "notification.read",
            "Notification",
            id,
            async () =>
            {
                var notification = await _repository.LockNotificationAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Notification was not found.");
                if (notification.UserId != userId)
                {
                    throw new ForbiddenOperationException("Only the recipient may mark this notification as read.");
                }

                notification.MarkRead(DateTimeOffset.UtcNow);
                return Map(notification);
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<WorkLogDto>> GetWorkLogsAsync(
        Guid? workOrderId,
        CancellationToken cancellationToken = default)
    {
        if (workOrderId is { } requestedWorkOrderId && requestedWorkOrderId != Guid.Empty)
        {
            await EnsureWorkOrderBranchAccessAsync(requestedWorkOrderId, cancellationToken);
        }

        var workLogs = await _repository.GetWorkLogsAsync(
            workOrderId,
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);
        return workLogs.Select(Map).ToList();
    }

    public async Task<WorkLogDto> GetWorkLogAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var workLog = await _repository.GetWorkLogAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Work log was not found.");
        await EnsureWorkOrderBranchAccessAsync(workLog.WorkOrderId, cancellationToken);
        return Map(workLog);
    }

    /// <summary>
    /// M2 §11.6 / G16: opens a WorkLog for the technician assigned to the work order
    /// (IN_PROGRESS or REWORK). The WorkOrder root is locked first (M2 §12.4); only
    /// one open record per technician and work order is allowed.
    /// </summary>
    public async Task<WorkLogDto> StartWorkLogAsync(
        Guid workOrderId,
        StartWorkLogRequest? request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "worklog.started",
            "WorkLog",
            null,
            async () =>
            {
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (order.Status is not (WorkOrderStatus.InProgress or WorkOrderStatus.Rework))
                {
                    throw new InvalidOperationException(
                        $"Work log can only be started for a work order in InProgress or Rework (it is {order.Status}).");
                }

                if (order.TechnicianId is not { } technicianId)
                {
                    throw new InvalidOperationException("Work order has no assigned technician.");
                }

                if (await _repository.HasOpenWorkLogAsync(workOrderId, technicianId, cancellationToken))
                {
                    throw new InvalidOperationException(
                        "An open work log already exists for this technician and work order.");
                }

                var workLog = WorkLog.Start(
                    workOrderId,
                    technicianId,
                    DateTimeOffset.UtcNow,
                    request?.Comment);
                await _repository.AddWorkLogAsync(workLog, cancellationToken);
                await AuditAsync(
                    "worklog.started",
                    "WorkLog",
                    workLog.Id,
                    $"workOrderId={workOrderId}; technicianId={technicianId}; startedAt={workLog.StartedAt:O}",
                    cancellationToken);
                await EmitAsync(
                    "WorkLogStarted",
                    new { workLogId = workLog.Id, workOrderId, technicianId },
                    cancellationToken);
                return Map(workLog);
            },
            cancellationToken);

    /// <summary>
    /// M2 §11.6 / G16: stops the open WorkLog of the technician assigned to the work
    /// order. minutes is calculated from the elapsed time; manual input is not accepted.
    /// </summary>
    public async Task<WorkLogDto> StopWorkLogAsync(
        Guid workOrderId,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "worklog.stopped",
            "WorkLog",
            null,
            async () =>
            {
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (order.TechnicianId is not { } technicianId)
                {
                    throw new InvalidOperationException("Work order has no assigned technician.");
                }

                var workLog = await _repository.LockOpenWorkLogAsync(workOrderId, technicianId, cancellationToken)
                    ?? throw new KeyNotFoundException("Open work log was not found.");
                workLog.Stop(DateTimeOffset.UtcNow);
                await AuditAsync(
                    "worklog.stopped",
                    "WorkLog",
                    workLog.Id,
                    $"workOrderId={workOrderId}; technicianId={technicianId}; endedAt={workLog.EndedAt:O}; minutes={workLog.Minutes}",
                    cancellationToken);
                await EmitAsync(
                    "WorkLogStopped",
                    new { workLogId = workLog.Id, workOrderId, technicianId, minutes = workLog.Minutes },
                    cancellationToken);
                return Map(workLog);
            },
            cancellationToken);

    public async Task<IReadOnlyList<RepairTaskDto>> GetRepairTasksAsync(
        Guid? workOrderId,
        CancellationToken cancellationToken = default)
    {
        if (workOrderId is { } requestedWorkOrderId && requestedWorkOrderId != Guid.Empty)
        {
            await EnsureWorkOrderBranchAccessAsync(requestedWorkOrderId, cancellationToken);
        }

        var tasks = await _repository.GetRepairTasksAsync(
            workOrderId,
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);
        return tasks.Select(Map).ToList();
    }

    public async Task<RepairTaskDto> GetRepairTaskAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var task = await _repository.GetRepairTaskAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Repair task was not found.");
        await EnsureWorkOrderBranchAccessAsync(task.WorkOrderId, cancellationToken);
        return Map(task);
    }

    /// <summary>
    /// G15 rev 11 §5.4 / S5.3: AddRepairTask creates a task in PLANNED for a work
    /// order that is not in QualityCheck/Completed/Delivered/Cancelled/Rejected.
    /// The WorkOrder root is locked first (M2 §12.4). The optional RepairTask-Key
    /// header (owner decision 2026-12-17) makes the create idempotent per work order:
    /// a repeated key with the same content returns the existing task without a
    /// second audit/outbox record, a different content gives 409.
    /// </summary>
    public async Task<RepairTaskDto> AddRepairTaskAsync(
        Guid workOrderId,
        AddRepairTaskRequest request,
        string? repairTaskKey = null,
        CancellationToken cancellationToken = default) =>
        (await AddRepairTaskWithReplayAsync(workOrderId, request, repairTaskKey, cancellationToken)).Task;

    /// <summary>
    /// Same command for callers that need to know whether the response is an
    /// idempotent replay of an earlier RepairTask-Key request (Replayed = true).
    /// </summary>
    public async Task<AddRepairTaskResult> AddRepairTaskWithReplayAsync(
        Guid workOrderId,
        AddRepairTaskRequest request,
        string? repairTaskKey = null,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentException("Request body is required.", nameof(request));
        }

        var normalizedKey = NormalizeRepairTaskKey(repairTaskKey);
        var normalizedDescription = RepairTask.NormalizeDescription(request.Description);
        var normalizedHours = RepairTask.NormalizeHours(request.PlannedHours);
        var fingerprint = ComputeRepairTaskFingerprint(normalizedDescription, normalizedHours);

        return await ExecuteAsync(
            "repairtask.added",
            "RepairTask",
            null,
            async () =>
            {
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");

                EnsureCanModifyRepairTask(order);
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (normalizedKey is not null)
                {
                    var existing = await _repository.GetRepairTaskByClientKeyAsync(
                        workOrderId,
                        normalizedKey,
                        cancellationToken);
                    if (existing is not null)
                    {
                        if (string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                        {
                            // G15 §6: a repeated status command does not create a second effect
                            // or a second audit row. The task is already in its effective state.
                            return new AddRepairTaskResult(Map(existing), Replayed: true);
                        }

                        throw new InvalidOperationException(
                            "RepairTask-Key was already used for this work order with a different description or planned hours (REPAIR_TASK_KEY_CONFLICT).");
                    }
                }

                EnsureRepairTaskWorkOrderAllowsComposition(order);

                var createdAt = DateTimeOffset.UtcNow;
                var task = RepairTask.Create(
                    workOrderId,
                    normalizedDescription,
                    normalizedHours,
                    createdAt,
                    normalizedKey,
                    normalizedKey is null ? null : fingerprint);
                await _repository.AddRepairTaskAsync(task, cancellationToken);
                await AuditRepairTaskStatusAsync(
                    "repairtask.added",
                    task,
                    workOrderId,
                    previousStatus: null,
                    newStatus: RepairTaskStatus.Planned,
                    reason: null,
                    actorUserId: _currentUser.UserId,
                    cancellationToken);
                await EmitAsync(
                    "RepairTaskAdded",
                    new
                    {
                        repairTaskId = task.Id,
                        workOrderId,
                        status = RepairTask.ToApiStatus(task.Status),
                        plannedHours = task.PlannedHours
                    },
                    cancellationToken);
                return new AddRepairTaskResult(Map(task), Replayed: false);
            },
            cancellationToken);
    }

    /// <summary>
    /// G15 rev 11 §5.4: UpdateRepairTask changes description and planned hours only
    /// while the task is PLANNED and the work order is not in a closed/quality state.
    /// Status is never changed by this command.
    /// </summary>
    public async Task<RepairTaskDto> UpdateRepairTaskAsync(
        Guid id,
        UpdateRepairTaskRequest request,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "repairtask.updated",
            "RepairTask",
            id,
            async () =>
            {
                if (request is null)
                {
                    throw new ArgumentException("Request body is required.", nameof(request));
                }

                var order = await LockRepairTaskWorkOrderAsync(id, cancellationToken);
                var task = await _repository.LockRepairTaskAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Repair task was not found.");

                EnsureCanModifyRepairTask(order);
                await EnsureWorkOrderBranchAccessAsync(order.Id, cancellationToken);
                EnsureRepairTaskWorkOrderAllowsComposition(order);
                task.Update(request.Description, request.PlannedHours);

                await AuditAsync(
                    "repairtask.updated",
                    "RepairTask",
                    task.Id,
                    SerializeRepairTaskAuditDetails(
                        task,
                        order.Id,
                        RepairTask.ToApiStatus(task.Status),
                        RepairTask.ToApiStatus(task.Status),
                        null,
                        _currentUser.UserId,
                        systemCode: null,
                        detail: $"description={task.Description}; plannedHours={task.PlannedHours.ToString("0.00", CultureInfo.InvariantCulture)}"),
                    cancellationToken);
                await EmitAsync(
                    "RepairTaskUpdated",
                    new
                    {
                        repairTaskId = task.Id,
                        workOrderId = order.Id,
                        status = RepairTask.ToApiStatus(task.Status),
                        plannedHours = task.PlannedHours
                    },
                    cancellationToken);
                return Map(task);
            },
            cancellationToken);

    /// <summary>
    /// G15 rev 11 §5.4: StartRepairTask (PLANNED -> IN_PROGRESS) is allowed only to
    /// the Technician assigned to the work order while the work order is InProgress
    /// (in REWORK the order must pass StartRework first).
    /// </summary>
    public async Task<RepairTaskDto> StartRepairTaskAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "repairtask.started",
            "RepairTask",
            id,
            async () =>
            {
                var order = await LockRepairTaskWorkOrderAsync(id, cancellationToken);
                var task = await _repository.LockRepairTaskAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Repair task was not found.");

                EnsureAssignedTechnicianOnly(order);
                await EnsureWorkOrderBranchAccessAsync(order.Id, cancellationToken);
                EnsureRepairTaskWorkOrderInProgress(order, "StartRepairTask");
                await TransitionRepairTaskAsync(
                    task,
                    order,
                    "repairtask.started",
                    "RepairTaskStarted",
                    task.Start,
                    cancellationToken);
                return Map(task);
            },
            cancellationToken);

    /// <summary>
    /// G15 rev 11 §5.4: CompleteRepairTask (IN_PROGRESS -> COMPLETED) is allowed
    /// only to the assigned Technician while the work order is InProgress.
    /// </summary>
    public async Task<RepairTaskDto> CompleteRepairTaskAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "repairtask.completed",
            "RepairTask",
            id,
            async () =>
            {
                var order = await LockRepairTaskWorkOrderAsync(id, cancellationToken);
                var task = await _repository.LockRepairTaskAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Repair task was not found.");

                EnsureAssignedTechnicianOnly(order);
                await EnsureWorkOrderBranchAccessAsync(order.Id, cancellationToken);
                EnsureRepairTaskWorkOrderInProgress(order, "CompleteRepairTask");
                await TransitionRepairTaskAsync(
                    task,
                    order,
                    "repairtask.completed",
                    "RepairTaskCompleted",
                    task.Complete,
                    cancellationToken);
                return Map(task);
            },
            cancellationToken);

    /// <summary>
    /// G15 rev 11 §5.4: CancelRepairTask (PLANNED/IN_PROGRESS -> CANCELLED) requires
    /// Dispatcher, Manager or Administrator and a non-empty reason (1..1000 after trim).
    /// </summary>
    public async Task<RepairTaskDto> CancelRepairTaskAsync(
        Guid id,
        CancelRepairTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            throw new ArgumentException("Request body is required.", nameof(request));
        }

        var reason = RepairTask.NormalizeReason(request.Reason);

        return await ExecuteAsync(
            "repairtask.cancelled",
            "RepairTask",
            id,
            async () =>
            {
                EnsureRepairTaskCanceller();
                var order = await LockRepairTaskWorkOrderAsync(id, cancellationToken);
                await EnsureWorkOrderBranchAccessAsync(order.Id, cancellationToken);
                var task = await _repository.LockRepairTaskAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Repair task was not found.");

                EnsureRepairTaskWorkOrderAllowsComposition(order);
                await TransitionRepairTaskAsync(
                    task,
                    order,
                    "repairtask.cancelled",
                    "RepairTaskCancelled",
                    () => task.Cancel(reason),
                    cancellationToken,
                    reason);
                return Map(task);
            },
            cancellationToken);
    }

    private async Task<WorkOrder> LockRepairTaskWorkOrderAsync(Guid repairTaskId, CancellationToken cancellationToken)
    {
        var existing = await _repository.GetRepairTaskAsync(repairTaskId, cancellationToken)
            ?? throw new KeyNotFoundException("Repair task was not found.");
        return await _repository.LockWorkOrderAsync(existing.WorkOrderId, cancellationToken)
            ?? throw new KeyNotFoundException("Work order was not found.");
    }

    private async Task TransitionRepairTaskAsync(
        RepairTask task,
        WorkOrder order,
        string action,
        string eventType,
        Action transition,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        var previousStatus = task.Status;
        transition();
        var newStatus = task.Status;

        await AuditRepairTaskStatusAsync(
            action,
            task,
            order.Id,
            previousStatus,
            newStatus,
            reason,
            _currentUser.UserId,
            cancellationToken);
        await EmitAsync(
            eventType,
            new
            {
                repairTaskId = task.Id,
                workOrderId = order.Id,
                status = RepairTask.ToApiStatus(newStatus)
            },
            cancellationToken);
    }

    private async Task EnsureNoOpenRepairTasksAsync(
        WorkOrder order,
        string targetStatus,
        CancellationToken cancellationToken)
    {
        if (await _repository.HasOpenRepairTasksAsync(order.Id, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Work order {order.Number} cannot move to {targetStatus} while PLANNED or IN_PROGRESS repair tasks exist (G15-X7).");
        }
    }

    /// <summary>
    /// G15 §5.4: when a WorkOrder becomes CANCELLED or REJECTED, open RepairTasks are
    /// cancelled in the same transaction by a system command with the exact code
    /// WORK_ORDER_CANCELLED/WORK_ORDER_REJECTED; completed tasks are preserved and
    /// the audit row is attributed to the persisted system actor.
    /// </summary>
    private async Task CancelOpenRepairTasksForWorkOrderAsync(WorkOrder order, string systemReasonCode, CancellationToken cancellationToken)
    {
        var openTasks = await _repository.LockOpenRepairTasksAsync(order.Id, cancellationToken);
        foreach (var task in openTasks)
        {
            var previousStatus = task.Status;
            task.Cancel(systemReasonCode);
            await AuditRepairTaskStatusAsync(
                "repairtask.cancelled",
                task,
                order.Id,
                previousStatus,
                RepairTaskStatus.Cancelled,
                systemReasonCode,
                SystemActor.UserId,
                cancellationToken,
                systemCode: systemReasonCode);
            await EmitAsync(
                "RepairTaskCancelled",
                new
                {
                    repairTaskId = task.Id,
                    workOrderId = order.Id,
                    status = RepairTask.ToApiStatus(task.Status),
                    reasonCode = systemReasonCode,
                    system = true
                },
                cancellationToken);
        }
    }

    private Task AuditRepairTaskStatusAsync(
        string action,
        RepairTask task,
        Guid workOrderId,
        RepairTaskStatus? previousStatus,
        RepairTaskStatus newStatus,
        string? reason,
        Guid? actorUserId,
        CancellationToken cancellationToken,
        string? systemCode = null) =>
        AuditAsync(
            action,
            "RepairTask",
            task.Id,
            SerializeRepairTaskAuditDetails(
                task,
                workOrderId,
                previousStatus is { } previous ? RepairTask.ToApiStatus(previous) : null,
                RepairTask.ToApiStatus(newStatus),
                reason,
                actorUserId,
                systemCode),
            cancellationToken,
            actorUserId);

    private static string SerializeRepairTaskAuditDetails(
        RepairTask task,
        Guid workOrderId,
        string? previousStatus,
        string newStatus,
        string? reason,
        Guid? actorUserId,
        string? systemCode = null,
        string? detail = null)
    {
        var payload = new
        {
            repair_task_id = task.Id,
            work_order_id = workOrderId,
            previous_status = previousStatus,
            new_status = newStatus,
            reason,
            system_code = systemCode,
            actor_user_id = actorUserId,
            request_id = CurrentRequestId(),
            detail
        };
        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    private static string? NormalizeRepairTaskKey(string? rawKey)
    {
        if (rawKey is null)
        {
            return null;
        }

        var key = rawKey.Trim(' ', '\t');
        if (!RepairTask.IsValidClientKey(key))
        {
            throw new ArgumentException(
                $"The RepairTask-Key must contain between {RepairTask.MinClientKeyLength} and {RepairTask.MaxClientKeyLength} visible ASCII characters except comma.",
                nameof(rawKey));
        }

        return key;
    }

    private static string ComputeRepairTaskFingerprint(string normalizedDescription, decimal normalizedPlannedHours)
    {
        var canonical = string.Concat(
            "repairtask.v1\n",
            normalizedDescription,
            "\n",
            normalizedPlannedHours.ToString("0.00", CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static void EnsureRepairTaskWorkOrderAllowsComposition(WorkOrder order)
    {
        if (order.Status is WorkOrderStatus.QualityCheck
            or WorkOrderStatus.Completed
            or WorkOrderStatus.Delivered
            or WorkOrderStatus.Cancelled
            or WorkOrderStatus.Rejected)
        {
            throw new InvalidOperationException(
                $"Repair tasks cannot be added or changed while the work order is {order.Status} (INVALID_STATE; G15-X6).");
        }
    }

    private static void EnsureRepairTaskWorkOrderInProgress(WorkOrder order, string command)
    {
        if (order.Status == WorkOrderStatus.InProgress)
        {
            return;
        }

        if (order.Status == WorkOrderStatus.Rework)
        {
            throw new InvalidOperationException(
                $"{command} is not allowed while the work order is Rework; run StartRework first (INVALID_STATE).");
        }

        throw new InvalidOperationException(
            $"{command} requires the work order in InProgress (it is {order.Status}; INVALID_STATE).");
    }

    private void EnsureCanModifyRepairTask(WorkOrder order)
    {
        var roles = _currentUser.Roles;
        if (roles.Contains("Administrator") || roles.Contains("Dispatcher"))
        {
            return;
        }

        if (roles.Contains("Technician") &&
            order.TechnicianId is { } technicianId &&
            _currentUser.UserId == technicianId)
        {
            return;
        }

        throw new ForbiddenOperationException(
            "Only the assigned Technician, Dispatcher or Administrator may add or update a repair task (G15-X11).");
    }

    private void EnsureAssignedTechnicianOnly(WorkOrder order)
    {
        if (order.TechnicianId is not { } technicianId || _currentUser.UserId != technicianId)
        {
            throw new ForbiddenOperationException(
                "Only the assigned Technician may start or complete a repair task (G15-X11).");
        }
    }

    private void EnsureRepairTaskCanceller()
    {
        var roles = _currentUser.Roles;
        if (roles.Contains("Administrator") || roles.Contains("Dispatcher") || roles.Contains("Manager"))
        {
            return;
        }

        throw new ForbiddenOperationException(
            "Only Dispatcher, Manager or Administrator may cancel a repair task (G15).");
    }

    private static RepairTaskDto Map(RepairTask task) =>
        new(
            task.Id,
            task.WorkOrderId,
            task.Description,
            task.PlannedHours,
            task.ActualHours,
            RepairTask.ToApiStatus(task.Status),
            task.CreatedAt,
            task.ClientKey);

    private static WorkLogDto Map(WorkLog workLog) =>
        new(
            workLog.Id,
            workLog.WorkOrderId,
            workLog.TechnicianId,
            workLog.StartedAt,
            workLog.EndedAt,
            workLog.Minutes,
            workLog.Comment);

    private static NotificationDto Map(Notification notification) =>
        new(
            notification.Id,
            notification.UserId,
            notification.Type,
            notification.Title,
            notification.Body,
            notification.EntityType,
            notification.EntityId,
            notification.ReadAt,
            notification.CreatedAt);

    private async Task NotifyCustomerAsync(
        Guid customerId,
        string type,
        string title,
        string body,
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken)
    {
        var recipients = await _repository.GetCustomerAccountUserIdsAsync(customerId, cancellationToken);
        foreach (var userId in recipients)
        {
            await _repository.AddNotificationAsync(
                Notification.Create(userId, type, title, body, entityType, entityId),
                cancellationToken);
        }
    }

    private async Task NotifyUserAsync(
        Guid? userId,
        string type,
        string title,
        string body,
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken)
    {
        if (userId is { } recipient && recipient != Guid.Empty)
        {
            await _repository.AddNotificationAsync(
                Notification.Create(recipient, type, title, body, entityType, entityId),
                cancellationToken);
        }
    }

    private static AppointmentDto Map(Appointment appointment) =>
        new(
            appointment.Id,
            appointment.WorkOrderId,
            appointment.TechnicianId,
            appointment.StartsAt,
            appointment.EndsAt,
            appointment.Status.ToString(),
            appointment.Note);

    private static DiagnosticDto Map(Diagnostic diagnostic) =>
        new(
            diagnostic.Id,
            diagnostic.WorkOrderId,
            diagnostic.AuthorId,
            diagnostic.FaultCategory,
            diagnostic.Conclusion,
            diagnostic.Complexity,
            diagnostic.EstimatedHours,
            diagnostic.IsFinal,
            diagnostic.CreatedAt);

    private static EstimateItemKind ParseEstimateItemKind(string? kind)
    {
        if (!string.IsNullOrWhiteSpace(kind) &&
            Enum.TryParse<EstimateItemKind>(kind.Trim(), ignoreCase: true, out var parsed) &&
            Enum.IsDefined(parsed))
        {
            return parsed;
        }

        throw new ArgumentException("Estimate item kind must be Labor, Part or Extra.", nameof(kind));
    }

    /// <summary>
    /// Adds/removes an EstimateItem through the repository without re-reading the
    /// tracked Estimate row: the in-memory totals (including G9 tax_amount and
    /// total_with_tax) must be written explicitly.
    /// </summary>
    private async Task PersistEstimateTotalsAsync(Estimate estimate, CancellationToken cancellationToken)
    {
        if (await _repository.UpdateEstimateTotalsAsync(
                estimate.Id,
                estimate.LaborTotal,
                estimate.PartsTotal,
                estimate.ExtraTotal,
                estimate.Total,
                estimate.TaxRate,
                estimate.TaxAmount,
                estimate.TotalWithTax,
                cancellationToken) == 0)
        {
            throw new InvalidOperationException("Estimate totals were not persisted; the estimate row was not found.");
        }
    }

    private static EstimateDto Map(Estimate estimate) =>
        new(
            estimate.Id,
            estimate.WorkOrderId,
            estimate.Version,
            estimate.Status.ToString(),
            estimate.LaborTotal,
            estimate.PartsTotal,
            estimate.ExtraTotal,
            estimate.Total,
            estimate.Currency,
            estimate.TaxRate,
            estimate.TaxAmount,
            estimate.TotalWithTax,
            estimate.ValidUntil,
            estimate.ApprovedBy,
            estimate.ApprovedAt,
            estimate.RejectionReason,
            estimate.CreatedAt,
            estimate.Items
                .OrderBy(item => item.Id)
                .Select(item => new EstimateItemDto(
                    item.Id,
                    item.Kind.ToString(),
                    item.Description,
                    item.PartId,
                    item.Quantity,
                    item.UnitPrice,
                    item.LineTotal))
                .ToList());

    /// <summary>
    /// Legacy schedule command. It must not bypass S5.4/G8: scheduling is only
    /// allowed through an existing active appointment of the assigned technician.
    /// The technicianId/technicianName fields in the request are intentionally ignored.
    /// </summary>
    public Task<WorkOrderDto> ScheduleWorkOrderAsync(
        Guid id,
        ScheduleWorkOrderRequest request,
        CancellationToken cancellationToken = default) =>
        ScheduleWorkFromAppointmentAsync(id, request.ScheduledAt, cancellationToken);

    /// <summary>
    /// M2 §11.7 ScheduleWork: APPROVED/WAITING_PARTS -> SCHEDULED requires an existing
    /// appointment in PLANNED/CONFIRMED for this work order and its technician whose
    /// interval contains the planned start. S5.4 (buffers/travel time, G8/D-07/D-08) is
    /// not implemented; this method only enforces the baseline appointment precondition.
    /// </summary>
    public async Task<WorkOrderDto> ScheduleWorkFromAppointmentAsync(
        Guid workOrderId,
        DateTimeOffset scheduledAt,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(
            "workorder.scheduled",
            "WorkOrder",
            workOrderId,
            async () =>
            {
                var requestId = await _repository.GetWorkOrderServiceRequestIdAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                var request = await _repository.LockServiceRequestAsync(requestId, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                var order = await _repository.LockWorkOrderAsync(workOrderId, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                EnsureTechnicianMayActOn(order);
                await EnsureWorkOrderBranchAccessAsync(workOrderId, cancellationToken);

                if (order.Status is not (WorkOrderStatus.Approved or WorkOrderStatus.WaitingParts))
                {
                    throw new InvalidOperationException(
                        $"ScheduleWork requires the work order in Approved or WaitingParts (it is {order.Status}).");
                }

                if (order.TechnicianId is null)
                {
                    throw new InvalidOperationException("Work order has no assigned technician.");
                }

                var workOrderBranchId = await _repository.GetWorkOrderBranchIdAsync(workOrderId, cancellationToken)
                    ?? throw new InvalidOperationException("Work order branch was not found.");
                var technicianBranches = await _repository.GetAccessibleBranchIdsAsync(
                    order.TechnicianId.Value,
                    cancellationToken);
                if (!technicianBranches.Contains(workOrderBranchId))
                {
                    throw new InvalidOperationException(
                        "Technician has no branch access to the work order branch (G8).");
                }

                var appointments = await _repository.GetAppointmentsAsync(workOrderId, null, cancellationToken);
                var hasAppointment = appointments.Any(appointment =>
                    appointment.TechnicianId == order.TechnicianId &&
                    appointment.Status != AppointmentStatus.Cancelled &&
                    appointment.StartsAt <= scheduledAt &&
                    scheduledAt < appointment.EndsAt);
                if (!hasAppointment)
                {
                    throw new InvalidOperationException(
                        "ScheduleWork requires an existing appointment in Planned/Confirmed for this work order and technician.");
                }

                var requestStatusBefore = request.Status;
                order.ScheduleFromAppointment();
                EnsureStatusPairAllowed(request, order);

                await AuditAsync(
                    "workorder.scheduled",
                    "WorkOrder",
                    order.Id,
                    $"{order.Number}; scheduledAt={scheduledAt:O}",
                    cancellationToken);
                await EmitAsync(
                    "WorkOrderStatusChanged",
                    new { workOrderId = order.Id, status = order.Status.ToString() },
                    cancellationToken);
                return Map(order, request);
            },
            cancellationToken);

    public Task<WorkOrderDto> StartWorkOrderAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(
            id,
            "workorder.started",
            order => order.Start(),
            cancellationToken,
            static (serviceRequest, _) =>
            {
                if (serviceRequest.Status == ServiceRequestStatus.Accepted)
                {
                    serviceRequest.MarkWorkStarted();
                }
            });

    public Task<WorkOrderDto> CompleteWorkOrderAsync(
        Guid id,
        CompleteWorkOrderRequest request,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(
            id,
            "workorder.completed",
            order => order.Complete(request.RepairResult, request.WarrantyDays),
            cancellationToken,
            guard: (order, token) => EnsureNoOpenRepairTasksAsync(order, "QualityCheck", token));

    public Task<WorkOrderDto> PassQualityAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(
            id,
            "workorder.quality.passed",
            order => order.PassQualityCheck(),
            cancellationToken,
            static (serviceRequest, _) => serviceRequest.Resolve(),
            guard: (order, token) => EnsureNoOpenRepairTasksAsync(order, "Completed", token));

    public Task<WorkOrderDto> FailQualityAsync(
        Guid id,
        FailQualityRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new ArgumentException("REWORK_REASON_REQUIRED: rework reason is required.");
        }

        var normalizedReason = request.Reason.Trim();
        return TransitionWorkOrderAsync(
            id,
            "workorder.quality.failed",
            order => order.FailQualityCheck(normalizedReason),
            cancellationToken,
            syncRequest: null,
            guard: null,
            afterTransition: async (order, token) =>
            {
                await AuditAsync(
                    "workorder.quality.rework",
                    "WorkOrder",
                    order.Id,
                    $"workOrderId={order.Id}; status=REWORK; reworkReason={normalizedReason}",
                    token);
            });
    }

    public Task<WorkOrderDto> DeliverAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        TransitionWorkOrderAsync(
            id,
            "workorder.delivered",
            order => order.Deliver(),
            cancellationToken,
            guard: (order, token) => EnsureNoOpenRepairTasksAsync(order, "Delivered", token));

    public async Task<WorkOrderDto> CancelWorkOrderAsync(
        Guid id,
        CancelWorkOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedReason = RequireReason(request.Reason);
        var initiator = NormalizeCancellationInitiator(request.Initiator);
        var reasonCode = NormalizeCancellationReasonCode(request.ReasonCode);

        if (initiator == "SYSTEM")
        {
            throw new ForbiddenOperationException(
                "System cancellation requires the dedicated system identity and is not exposed through the human API.");
        }

        if (initiator == "CUSTOMER" && reasonCode != "CUSTOMER_DECLINED")
        {
            throw new ArgumentException("CUSTOMER initiation requires reason code CUSTOMER_DECLINED.", nameof(request));
        }

        if (initiator == "SERVICE_CENTER" && reasonCode == "CUSTOMER_DECLINED")
        {
            throw new ArgumentException("CUSTOMER_DECLINED must use CUSTOMER as the cancellation initiator.", nameof(request));
        }

        var actorId = RequireUser();
        var isManager = _currentUser.Roles.Contains("Manager", StringComparer.OrdinalIgnoreCase);
        var canDispatch = _currentUser.Roles.Any(role =>
            role.Equals("Dispatcher", StringComparison.OrdinalIgnoreCase) ||
            role.Equals("Administrator", StringComparison.OrdinalIgnoreCase));

        if (!isManager && !canDispatch)
        {
            throw new ForbiddenOperationException("Only Dispatcher or Manager may cancel a work order.");
        }

        return await CancelWorkOrderCoreAsync(
            id,
            initiator,
            reasonCode,
            normalizedReason,
            actorId,
            isManager,
            cancellationToken);
    }

    /// <summary>
    /// Trusted SYSTEM cancellation entry point. It is not exposed through HTTP: only the
    /// persisted system actor (seeded by migration S72SystemActor, no password, no roles)
    /// may call it, and it is limited to work orders whose repair has not started yet.
    /// </summary>
    public async Task<WorkOrderDto> CancelWorkOrderBySystemAsync(
        Guid id,
        SystemCancelWorkOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!_currentUser.IsAuthenticated ||
            _currentUser.UserId != SystemActor.UserId ||
            _currentUser.Roles.Count > 0)
        {
            throw new ForbiddenOperationException(
                "System cancellation is available only to the dedicated persisted system actor.");
        }

        var normalizedReason = RequireReason(request.Reason);
        var reasonCode = NormalizeCancellationReasonCode(request.ReasonCode);

        if (reasonCode == "CUSTOMER_DECLINED")
        {
            throw new ArgumentException(
                "CUSTOMER_DECLINED requires CUSTOMER initiation and cannot be used by SYSTEM.",
                nameof(request));
        }

        return await CancelWorkOrderCoreAsync(
            id,
            "SYSTEM",
            reasonCode,
            normalizedReason,
            SystemActor.UserId,
            isManager: false,
            cancellationToken);
    }

    private async Task<WorkOrderDto> CancelWorkOrderCoreAsync(
        Guid id,
        string initiator,
        string reasonCode,
        string normalizedReason,
        Guid actorId,
        bool isManager,
        CancellationToken cancellationToken)
    {
        // M2 §12.4: resolve the immutable parent id first, then lock ServiceRequest -> WorkOrder -> PartReservation.
        var serviceRequestId = await _repository.GetWorkOrderServiceRequestIdAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Work order was not found.");

        var cancellation = await _transactions.ExecuteAsync(
            async token =>
            {
                var serviceRequest = await _repository.LockServiceRequestAsync(serviceRequestId, token)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(serviceRequest.BranchId, token);

                var order = await _repository.LockWorkOrderAsync(id, token)
                    ?? throw new KeyNotFoundException("Work order was not found.");

                if (order.ServiceRequestId != serviceRequest.Id)
                {
                    throw new InvalidOperationException("Work order parent changed while cancellation was being prepared.");
                }

                var requiresManager = order.StartedAt is not null || order.Status == WorkOrderStatus.Completed;
                if (requiresManager && initiator == "SYSTEM")
                {
                    throw new InvalidOperationException(
                        "SYSTEM cancellation is allowed only before the repair has started.");
                }

                if (requiresManager && !isManager)
                {
                    throw new ForbiddenOperationException(
                        "Cancellation after repair start, and cancellation of a completed order, requires Manager confirmation.");
                }

                var requestStatusBefore = serviceRequest.Status;
                var statusBefore = order.Status;
                var cancelledAt = DateTimeOffset.UtcNow;
                order.Cancel(initiator, reasonCode, normalizedReason, actorId, cancelledAt);

                // G15-X6/X7: open RepairTasks are cancelled in the same transaction as the
                // order cancellation by the system command with the exact reason code.
                await CancelOpenRepairTasksForWorkOrderAsync(order, "WORK_ORDER_CANCELLED", token);

                if (serviceRequest.Status == ServiceRequestStatus.Resolved)
                {
                    // A completed but not delivered order is cancelled only by Manager; close the resolved request.
                    serviceRequest.Close(normalizedReason);
                }
                else if (initiator == "CUSTOMER")
                {
                    serviceRequest.CloseForCustomerCancellation(normalizedReason);
                }
                else
                {
                    serviceRequest.ReturnToTriage();
                }

                EnsureStatusPairAllowed(serviceRequest, order);

                var reservations = await _repository.LockReservationsForWorkOrderAsync(order.Id, token);
                var releaseTargets = new List<(Guid ReservationId, string ExternalReservationId)>();

                foreach (var reservation in reservations)
                {
                    if (reservation.Status is ReservationStatus.Pending or ReservationStatus.Failed)
                    {
                        var reservationStatusBefore = reservation.Status;
                        reservation.MarkCancelled(
                            "Work order was cancelled before a confirmed external reservation remained active.");
                        await AuditAsync(
                            "part.reservation.cancelled",
                            "PartReservation",
                            reservation.Id,
                            $"workOrderId={order.Id}; status={reservationStatusBefore}->Cancelled; cancellation={initiator}",
                            token);
                    }
                    else if (reservation.Status is ReservationStatus.Reserved or ReservationStatus.Partial or ReservationStatus.ReleaseFailed)
                    {
                        var externalReservationId = reservation.ExternalReservationId;
                        reservation.MarkPendingRelease();
                        await AuditAsync(
                            "part.reservation.release_requested",
                            "PartReservation",
                            reservation.Id,
                            $"{externalReservationId}; reason=work order cancelled; initiator={initiator}",
                            token);

                        if (!string.IsNullOrWhiteSpace(externalReservationId))
                        {
                            releaseTargets.Add((reservation.Id, externalReservationId));
                        }
                        else
                        {
                            reservation.MarkReleaseFailed("Reserved state has no external reservation id; manual reconciliation is required.");
                            await AuditAsync(
                                "part.reservation.release_failed",
                                "PartReservation",
                                reservation.Id,
                                "Missing external reservation id during work-order cancellation.",
                                token);
                        }
                    }
                    // PendingRelease is already in flight; Released and Cancelled are terminal.
                }

                if (requiresManager)
                {
                    await AuditAsync(
                        "workorder.cancel.manager_confirmed",
                        "WorkOrder",
                        id,
                        $"confirmedBy={actorId}; initiator={initiator}; previousStatus={statusBefore}",
                        token);
                }

                await AuditAsync(
                    "workorder.cancelled",
                    "WorkOrder",
                    id,
                    $"initiator={initiator}; reasonCode={reasonCode}; reason={normalizedReason}; cancelledBy={actorId}; cancelledAt={cancelledAt:O}; previousStatus={statusBefore}",
                    token);

                if (serviceRequest.Status != requestStatusBefore)
                {
                    await AuditAsync(
                        "request.status_synced",
                        "ServiceRequest",
                        serviceRequest.Id,
                        $"{requestStatusBefore}->{serviceRequest.Status}; workOrderId={id}; action=workorder.cancelled; initiator={initiator}",
                        token);
                    await EmitAsync(
                        "ServiceRequestStatusChanged",
                        new { requestId = serviceRequest.Id, status = serviceRequest.Status.ToString() },
                        token);
                }

                await EmitAsync(
                    "WorkOrderStatusChanged",
                    new { workOrderId = id, status = order.Status.ToString() },
                    token);
                await EmitAsync(
                    "WorkOrderCancelled",
                    new
                    {
                        workOrderId = id,
                        initiator,
                        reasonCode,
                        reason = normalizedReason,
                        cancelledBy = actorId,
                        cancelledAt
                    },
                    token);

                return new WorkOrderCancellation(Map(order, serviceRequest), releaseTargets);
            },
            cancellationToken);

        // The local cancellation is committed before the external release request. Failed releases remain retryable.
        foreach (var target in cancellation.ReleaseTargets)
        {
            try
            {
                await _inventory.ReleaseAsync(target.ExternalReservationId, new InventoryReleaseRequest(null, "work_order_cancelled"), cancellationToken);
                await CompleteReservationReleaseAsync(target.ReservationId, cancellationToken);
            }
            catch (Exception exception)
            {
                await RecordReservationReleaseFailureAsync(target.ReservationId, exception.Message);
            }
        }

        return cancellation.Order;
    }
    public async Task<IReadOnlyList<PartDto>> GetPartsAsync(CancellationToken cancellationToken = default)
    {
        var parts = await _repository.GetPartsAsync(cancellationToken);
        return parts.Select(part => Map(part)).ToList();
    }

    public async Task<PartDto> CreatePartAsync(
        CreatePartRequest request,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteAsync(
            "part.created",
            "Part",
            null,
            async () =>
            {
                var part = Part.Create(request.Sku, request.Name, request.Unit, request.UnitPrice);
                await _repository.AddPartAsync(part, cancellationToken);
                await AuditAsync("part.created", "Part", part.Id, part.Sku, cancellationToken);
                return Map(part);
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<ReservationDto>> GetReservationsAsync(
        Guid? workOrderId,
        CancellationToken cancellationToken = default)
    {
        if (workOrderId is { } requestedWorkOrderId && requestedWorkOrderId != Guid.Empty)
        {
            await EnsureWorkOrderBranchAccessAsync(requestedWorkOrderId, cancellationToken);
        }

        var reservations = await _repository.GetReservationsAsync(
            workOrderId,
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);
        return reservations.Select(reservation => Map(reservation)).ToList();
    }

    public async Task<ReservationDto> ReservePartAsync(
        Guid workOrderId,
        ReservePartRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Quantity <= 0)
        {
            throw new ArgumentException("Quantity must be positive.", nameof(request));
        }

        var part = await _repository.GetPartAsync(request.PartId, cancellationToken)
            ?? throw new KeyNotFoundException("Part was not found.");

        // Lock order for the WorkOrder + Parts composite is WorkOrder -> PartReservation.
        // The external 1C call is never made while a transaction is open.
        var attempt = await _transactions.ExecuteAsync(
            async token =>
            {
                var order = await _repository.LockWorkOrderAsync(workOrderId, token)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                await EnsureWorkOrderBranchAccessAsync(workOrderId, token);

                if (order.Status is WorkOrderStatus.Cancelled or WorkOrderStatus.Delivered or WorkOrderStatus.Rejected)
                {
                    throw new InvalidOperationException("Parts cannot be reserved for a closed work order.");
                }

                var existing = await _repository.GetReservationForWorkOrderPartForUpdateAsync(
                    order.Id,
                    part.Id,
                    token);

                if (existing is not null)
                {
                    if (existing.Status is (ReservationStatus.Pending or ReservationStatus.Reserved
                            or ReservationStatus.Partial or ReservationStatus.Timeout
                            or ReservationStatus.PendingRelease or ReservationStatus.ReleaseFailed)
                        && existing.Quantity != request.Quantity)
                    {
                        throw new InvalidOperationException(
                            $"Reservation for {part.Sku} already exists with quantity {existing.Quantity}; requested {request.Quantity}.");
                    }

                    if (existing.Status is ReservationStatus.Reserved or ReservationStatus.Partial)
                    {
                        return new ReservationAttempt(existing, NeedsInventoryCall: false);
                    }

                    if (existing.Status is ReservationStatus.PendingRelease or ReservationStatus.ReleaseFailed)
                    {
                        throw new InvalidOperationException(
                            "A release is already pending for this reservation; retry the release first.");
                    }

                    if (existing.Status is ReservationStatus.Pending or ReservationStatus.Timeout)
                    {
                        return new ReservationAttempt(existing, NeedsInventoryCall: true);
                    }
                }

                var reservation = PartReservation.Create(order.Id, part.Id, request.Quantity);
                await _repository.AddReservationAsync(reservation, token);
                await AuditAsync(
                    "part.reservation.requested",
                    "PartReservation",
                    reservation.Id,
                    $"{part.Sku} x{request.Quantity}",
                    token);
                return new ReservationAttempt(reservation, NeedsInventoryCall: true);
            },
            cancellationToken);

        if (!attempt.NeedsInventoryCall)
        {
            return Map(attempt.Reservation, part);
        }

        var reservationId = attempt.Reservation.Id;
        var requestId = $"sf-{workOrderId:N}-{part.Id:N}-{reservationId:N}";
        var payloadHash = ComputeInventoryPayloadHash(
            workOrderId,
            "warehouse-01",
            part.Sku,
            attempt.Reservation.Quantity);
        var reservationRequest = new InventoryReservationRequest(
            requestId,
            "warehouse-01",
            new[] { new InventoryReservationItem(part.Sku, attempt.Reservation.Quantity) },
            payloadHash,
            workOrderId);
        var inventoryResult = await ReserveInventoryWithRetryAsync(reservationRequest, cancellationToken);

        var inventoryStatus = (inventoryResult.Status ?? string.Empty).Trim().ToLowerInvariant();
        var inventoryTimedOut = inventoryStatus == "timeout";
        var reservedQuantity = inventoryResult.Items
            .Where(item => string.Equals(item.Sku, part.Sku, StringComparison.OrdinalIgnoreCase))
            .Sum(item => item.Reserved);
        var inventoryFull = inventoryStatus == "reserved"
            && (inventoryResult.Items.Count == 0 || reservedQuantity >= attempt.Reservation.Quantity);
        var inventoryPartial = inventoryStatus == "partial"
            || (reservedQuantity > 0 && reservedQuantity < attempt.Reservation.Quantity);
        var inventoryHasReservation = inventoryFull || (inventoryPartial && reservedQuantity > 0);
        var externalReservationId = inventoryResult.ReservationId ?? inventoryResult.RequestId;

        var finalization = await _transactions.ExecuteAsync(
            async token =>
            {
                // M2 12.4 lock order: ServiceRequest -> WorkOrder -> PartReservation.
                var serviceRequestId = await _repository.GetWorkOrderServiceRequestIdAsync(workOrderId, token)
                    ?? throw new KeyNotFoundException("Work order was not found.");
                var request = await _repository.LockServiceRequestAsync(serviceRequestId, token)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, token);
                var order = await _repository.LockWorkOrderAsync(workOrderId, token)
                    ?? throw new KeyNotFoundException("Work order was not found.");

                var tracked = await _repository.GetReservationForUpdateAsync(reservationId, token)
                    ?? throw new KeyNotFoundException("Reservation was not found.");

                if (tracked.Status == ReservationStatus.Cancelled)
                {
                    if (inventoryHasReservation && !string.IsNullOrWhiteSpace(externalReservationId))
                    {
                        // The reservation was cancelled locally (work order cancel) while the
                        // external call was in flight. CANCELLED stays terminal; the late
                        // external reservation is persisted as a compensation handle before
                        // the release call. This makes a failed release retryable after commit
                        // and even after process restart.
                        tracked.RecordLateExternalReservation(externalReservationId);
                        await AuditAsync(
                            "part.reservation.late_release_requested",
                            "PartReservation",
                            tracked.Id,
                            $"{externalReservationId}; late confirmation for a cancelled reservation",
                            token);
                        return new ReservationFinalization(
                            tracked,
                            externalReservationId,
                            KeepCancelled: true);
                    }

                    return new ReservationFinalization(tracked, null, KeepCancelled: false);
                }

                if (tracked.Status is not (ReservationStatus.Pending or ReservationStatus.Timeout))
                {
                    return new ReservationFinalization(tracked, null, KeepCancelled: false);
                }

                if (inventoryTimedOut)
                {
                    var timeoutReason = inventoryResult.Error ?? "1C request timed out; reconciliation is pending.";
                    if (tracked.TryMarkTimedOut(null, timeoutReason))
                    {
                        await AuditAsync(
                            "part.reservation.timeout",
                            "PartReservation",
                            tracked.Id,
                            $"{part.Sku} x{tracked.Quantity}: {timeoutReason}",
                            token);
                    }

                    return new ReservationFinalization(tracked, null, KeepCancelled: false);
                }

                if (order.Status is WorkOrderStatus.Cancelled or WorkOrderStatus.Delivered or WorkOrderStatus.Rejected)
                {
                    if (inventoryHasReservation && !string.IsNullOrWhiteSpace(externalReservationId))
                    {
                        tracked.TryMarkCancellationRelease(
                            externalReservationId,
                            "Work order was closed before the reservation was confirmed; releasing the late reservation.");
                        await AuditAsync(
                            "part.reservation.release_requested",
                            "PartReservation",
                            tracked.Id,
                            $"{externalReservationId}; reason=late reservation for a closed work order",
                            token);
                        return new ReservationFinalization(
                            tracked,
                            externalReservationId,
                            KeepCancelled: false);
                    }

                    tracked.MarkCancelled("Work order was closed before the reservation was confirmed.");
                    await AuditAsync(
                        "part.reservation.cancelled",
                        "PartReservation",
                        tracked.Id,
                        $"{part.Sku} x{tracked.Quantity}: work order closed",
                        token);
                    return new ReservationFinalization(tracked, null, KeepCancelled: false);
                }

                if (inventoryPartial)
                {
                    var partialReason =
                        $"1C partially reserved {reservedQuantity} of {tracked.Quantity} for {part.Sku}; " +
                        "the partial reservation is being released.";
                    if (tracked.TryMarkPartial(externalReservationId ?? requestId, reservedQuantity, partialReason))
                    {
                        await AuditAsync(
                            "part.reservation.partial",
                            "PartReservation",
                            tracked.Id,
                            $"{part.Sku}: requested={tracked.Quantity}; reserved={reservedQuantity}; externalReservationId={externalReservationId}",
                            token);
                    }

                    return new ReservationFinalization(tracked, externalReservationId, KeepCancelled: false);
                }

                var applied = inventoryFull
                    ? tracked.TryMarkReserved(externalReservationId ?? requestId)
                    : tracked.TryMarkFailed(inventoryResult.Error ?? "1C did not reserve the part.");

                if (!applied)
                {
                    return new ReservationFinalization(tracked, null, KeepCancelled: false);
                }

                if (inventoryFull)
                {
                    await _repository.AddWorkOrderPartsCostAsync(
                        order.Id,
                        part.UnitPrice * tracked.Quantity,
                        token);
                    await EmitAsync(
                        "PartReserved",
                        new { workOrderId = order.Id, part.Sku, tracked.Quantity },
                        token);

                    // ER 6.3: waiting for parts moves an approved/scheduled/started order
                    // to WAITING_PARTS; a started order also moves its request to WAITING_PARTS.
                    if (order.Status is WorkOrderStatus.Approved or WorkOrderStatus.Scheduled or WorkOrderStatus.InProgress)
                    {
                        var requestStatusBefore = request.Status;
                        order.WaitForParts();

                        if (order.StartedAt is not null && request.Status == ServiceRequestStatus.InProgress)
                        {
                            request.WaitForParts();
                        }

                        EnsureStatusPairAllowed(request, order);

                        if (request.Status != requestStatusBefore)
                        {
                            await AuditAsync(
                                "request.status_synced",
                                "ServiceRequest",
                                request.Id,
                                $"{requestStatusBefore}->{request.Status}; workOrderId={order.Id}; action=part.reserved",
                                token);
                            await EmitAsync(
                                "ServiceRequestStatusChanged",
                                new { requestId = request.Id, status = request.Status.ToString() },
                                token);
                        }

                        await EmitAsync(
                            "WorkOrderStatusChanged",
                            new { workOrderId = order.Id, status = order.Status.ToString() },
                            token);
                    }
                }

                await AuditAsync(
                    "part.reserved",
                    "PartReservation",
                    tracked.Id,
                    $"{part.Sku} x{tracked.Quantity}: {tracked.Status}",
                    token);
                return new ReservationFinalization(tracked, null, KeepCancelled: false);
            },
            cancellationToken);

        if (!string.IsNullOrWhiteSpace(finalization.ReleaseExternalId))
        {
            if (finalization.KeepCancelled)
            {
                await ReleaseLateCancelledReservationAsync(
                    reservationId,
                    finalization.ReleaseExternalId,
                    cancellationToken);
            }
            else
            {
                try
                {
                    await _inventory.ReleaseAsync(finalization.ReleaseExternalId, new InventoryReleaseRequest(requestId, "late_reservation_compensation"), cancellationToken);
                    await CompleteReservationReleaseAsync(reservationId, cancellationToken);
                }
                catch (Exception exception)
                {
                    await RecordReservationReleaseFailureAsync(reservationId, exception.Message);
                }
            }
        }

        return Map(finalization.Reservation, part);
    }

    public async Task<ReservationDto> ReleaseReservationAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var preparation = await _transactions.ExecuteAsync(
            async token =>
            {
                var reservation = await _repository.GetReservationForUpdateAsync(id, token)
                    ?? throw new KeyNotFoundException("Reservation was not found.");
                await EnsureWorkOrderBranchAccessAsync(reservation.WorkOrderId, token);
                var part = await _repository.GetPartAsync(reservation.PartId, token);

                if (reservation.Status == ReservationStatus.Released ||
                    (reservation.Status == ReservationStatus.Cancelled &&
                     string.IsNullOrWhiteSpace(reservation.ExternalReservationId)))
                {
                    return new ReservationReleasePreparation(
                        Map(reservation, part),
                        NeedsInventoryRelease: false,
                        ExternalReservationId: null);
                }

                if (reservation.Status is ReservationStatus.Pending or ReservationStatus.Failed or ReservationStatus.Timeout)
                {
                    throw new InvalidOperationException("Only a reserved part can be released.");
                }

                if (reservation.Status is ReservationStatus.Reserved or ReservationStatus.Partial or ReservationStatus.ReleaseFailed)
                {
                    reservation.MarkPendingRelease();
                    await AuditAsync(
                        "part.reservation.release_requested",
                        "PartReservation",
                        id,
                        reservation.ExternalReservationId,
                        token);
                }

                return new ReservationReleasePreparation(
                    Map(reservation, part),
                    NeedsInventoryRelease: true,
                    ExternalReservationId: reservation.ExternalReservationId);
            },
            cancellationToken);

        if (!preparation.NeedsInventoryRelease)
        {
            return preparation.Reservation;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(preparation.ExternalReservationId))
            {
                var release = await _inventory.ReleaseAsync(
                    preparation.ExternalReservationId,
                    new InventoryReleaseRequest(id.ToString(), "manual_release"),
                    cancellationToken);

                if (release is { Status: "releasing" })
                {
                    var reconciled = await _inventory.ReconcileAsync(preparation.ExternalReservationId, cancellationToken);
                    if (reconciled is null || !string.Equals(reconciled.Status, "released", StringComparison.OrdinalIgnoreCase))
                    {
                        return preparation.Reservation;
                    }
                }
            }

            return await CompleteReservationReleaseAsync(id, cancellationToken);
        }
        catch (Exception exception)
        {
            await RecordReservationReleaseFailureAsync(id, exception.Message);
            throw;
        }
    }

    private async Task<ReservationDto> CompleteReservationReleaseAsync(
        Guid reservationId,
        CancellationToken cancellationToken)
    {
        return await _transactions.ExecuteAsync(
            async token =>
            {
                var tracked = await _repository.GetReservationForUpdateAsync(reservationId, token)
                    ?? throw new KeyNotFoundException("Reservation was not found.");

                if (tracked.Status is ReservationStatus.PendingRelease or ReservationStatus.ReleaseFailed or ReservationStatus.Partial)
                {
                    tracked.MarkReleased();
                    await AuditAsync(
                        "part.reservation.released",
                        "PartReservation",
                        reservationId,
                        tracked.ExternalReservationId,
                        token);
                }
                else if (tracked.Status == ReservationStatus.Cancelled &&
                         !string.IsNullOrWhiteSpace(tracked.ExternalReservationId))
                {
                    var externalReservationId = tracked.ExternalReservationId;
                    tracked.MarkLateExternalReservationReleased();
                    await AuditAsync(
                        "part.reservation.late_released",
                        "PartReservation",
                        reservationId,
                        externalReservationId,
                        token);
                }

                var part = await _repository.GetPartAsync(tracked.PartId, token);
                return Map(tracked, part);
            },
            cancellationToken);
    }

    private async Task ReleaseLateCancelledReservationAsync(
        Guid reservationId,
        string externalReservationId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _inventory.ReleaseAsync(externalReservationId, new InventoryReleaseRequest(null, "late_reservation_release"), cancellationToken);
            await _transactions.ExecuteAsync(
                async token =>
                {
                    var tracked = await _repository.GetReservationForUpdateAsync(reservationId, token)
                        ?? throw new KeyNotFoundException("Reservation was not found.");
                    if (tracked.Status == ReservationStatus.Cancelled &&
                        string.Equals(
                            tracked.ExternalReservationId,
                            externalReservationId,
                            StringComparison.Ordinal))
                    {
                        tracked.MarkLateExternalReservationReleased();
                    }

                    await AuditAsync(
                        "part.reservation.late_released",
                        "PartReservation",
                        reservationId,
                        externalReservationId,
                        token);
                    return true;
                },
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            await _transactions.ExecuteAsync(
                async token =>
                {
                    // Keep the external reservation id on the terminal Cancelled row.
                    // POST /reservations/{id}/release can then retry the compensation.
                    await AuditAsync(
                        "part.reservation.late_release_failed",
                        "PartReservation",
                        reservationId,
                        $"{externalReservationId}: {exception.Message}",
                        token);
                    return true;
                },
                CancellationToken.None);
        }
    }

    private async Task RecordReservationReleaseFailureAsync(
        Guid reservationId,
        string message)
    {
        await _transactions.ExecuteAsync(
            async token =>
            {
                var tracked = await _repository.GetReservationForUpdateAsync(reservationId, token);
                if (tracked is not null &&
                    (tracked.Status is ReservationStatus.PendingRelease or ReservationStatus.ReleaseFailed or ReservationStatus.Partial ||
                     (tracked.Status == ReservationStatus.Cancelled &&
                      !string.IsNullOrWhiteSpace(tracked.ExternalReservationId))))
                {
                    if (tracked.Status is ReservationStatus.PendingRelease or ReservationStatus.ReleaseFailed or ReservationStatus.Partial)
                    {
                        tracked.MarkReleaseFailed(message);
                    }

                    await AuditAsync(
                        tracked.Status == ReservationStatus.Cancelled
                            ? "part.reservation.late_release_failed"
                            : "part.reservation.release_failed",
                        "PartReservation",
                        reservationId,
                        message,
                        token);
                }

                return true;
            },
            CancellationToken.None);
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var logs = await _repository.GetAuditLogsAsync(
            Math.Max(0, (page - 1) * pageSize),
            Math.Clamp(pageSize, 1, 200),
            cancellationToken);

        var unmasked = PiiPolicy.CanViewUnmaskedPii(_currentUser.Roles);
        return logs.Select(log => new AuditLogDto(
            log.Id,
            log.UserId,
            log.Action,
            log.EntityType,
            log.EntityId,
            MaskAuditDetails(log.Action, log.Details, unmasked),
            log.RequestId,
            log.CreatedAt)).ToList();
    }

    private static string MaskAuditDetails(string action, string details, bool unmasked)
    {
        if (unmasked)
        {
            return details;
        }

        var masked = PiiMasker.MaskText(details);
        return action is "contact.created" or "contact.primary_set" or "contact.deactivated"
            ? PiiMasker.MaskName(masked)
            : masked;
    }

    public async Task<RetentionPurgeDto> PurgeExpiredAuditLogsAsync(
        CancellationToken cancellationToken = default)
    {
        return await ExecuteAsync(
            "audit.retention_purged",
            "AuditLog",
            Guid.Empty,
            async () =>
            {
                var deleted = await _repository.PurgeExpiredAuditLogsAsync(cancellationToken);
                if (deleted > 0)
                {
                    await AuditAsync(
                        "audit.retention_purged",
                        "AuditLog",
                        Guid.Empty,
                        JsonSerializer.Serialize(new { deleted }, JsonOptions),
                        cancellationToken);
                }

                return new RetentionPurgeDto(deleted);
            },
            cancellationToken);
    }

    public async Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = await _repository.GetDashboardAsync(
            await GetStaffBranchScopeAsync(cancellationToken),
            cancellationToken);
        return new DashboardDto(
            snapshot.Customers,
            snapshot.Assets,
            snapshot.OpenRequests,
            snapshot.ActiveWorkOrders,
            snapshot.CompletedWorkOrders,
            snapshot.TotalRepairCost);
    }

    private async Task<ServiceRequestDto> TransitionRequestAsync(
        Guid id,
        string action,
        Action<ServiceRequest> transition,
        CancellationToken cancellationToken)
    {
        return await ExecuteAsync(
            action,
            "ServiceRequest",
            id,
            async () =>
            {
                var request = await _repository.LockServiceRequestAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, cancellationToken);

                transition(request);
                await AuditAsync(action, "ServiceRequest", id, request.Number, cancellationToken);
                await EmitAsync(
                    "ServiceRequestStatusChanged",
                    new { requestId = id, status = request.Status.ToString() },
                    cancellationToken);
                return Map(request);
            },
            cancellationToken);
    }

    private Task<WorkOrderDto> TransitionWorkOrderAsync(
        Guid id,
        string action,
        Action<WorkOrder> transition,
        CancellationToken cancellationToken,
        Action<ServiceRequest, WorkOrder>? syncRequest = null,
        Func<WorkOrder, CancellationToken, Task>? guard = null,
        Func<WorkOrder, CancellationToken, Task>? afterTransition = null) =>
        TransitionWorkOrderCoreAsync(id, action, transition, syncRequest, cancellationToken, guard, afterTransition);

    private async Task<WorkOrderDto> TransitionWorkOrderCoreAsync(
        Guid id,
        string action,
        Action<WorkOrder> transition,
        Action<ServiceRequest, WorkOrder>? syncRequest,
        CancellationToken cancellationToken,
        Func<WorkOrder, CancellationToken, Task>? guard = null,
        Func<WorkOrder, CancellationToken, Task>? afterTransition = null)
    {
        return await ExecuteAsync(
            action,
            "WorkOrder",
            id,
            async () =>
            {
                var order = await _repository.LockWorkOrderAsync(id, cancellationToken)
                    ?? throw new KeyNotFoundException("Work order was not found.");

                EnsureTechnicianMayActOn(order);

                // M2 12.4: fixed lock order ServiceRequest -> WorkOrder -> PartReservation.
                // The WO row is already locked above; lock the SR row unconditionally so
                // the pair is checked and broadcast under a consistent lock order.
                var request = await _repository.LockServiceRequestAsync(order.ServiceRequestId, cancellationToken)
                    ?? throw new KeyNotFoundException("Service request was not found.");
                await EnsureBranchAccessAsync(request.BranchId, cancellationToken);

                if (guard is not null)
                {
                    await guard(order, cancellationToken);
                }

                var requestStatusBefore = request.Status;
                transition(order);
                syncRequest?.Invoke(request, order);
                if (afterTransition is not null)
                {
                    await afterTransition(order, cancellationToken);
                }

                // M2 12.3: the pair is validated right before commit; violations roll back.
                EnsureStatusPairAllowed(request, order);

                await AuditAsync(action, "WorkOrder", id, order.Number, cancellationToken);
                await EmitAsync(
                    "WorkOrderStatusChanged",
                    new { workOrderId = id, status = order.Status.ToString() },
                    cancellationToken);

                if (request.Status != requestStatusBefore)
                {
                    await AuditAsync(
                        "request.status_synced",
                        "ServiceRequest",
                        request.Id,
                        $"{requestStatusBefore}->{request.Status}; workOrderId={id}; action={action}",
                        cancellationToken);
                    await EmitAsync(
                        "ServiceRequestStatusChanged",
                        new { requestId = request.Id, status = request.Status.ToString() },
                        cancellationToken);
                }

                return Map(order, request);
            },
            cancellationToken);
    }

    private Task<T> ExecuteAsync<T>(
        string action,
        string entityType,
        Guid? entityId,
        Func<Task<T>> operation,
        CancellationToken cancellationToken) =>
        _transactions.ExecuteAsync(_ => operation(), cancellationToken);

    private async Task<string> AllocateBusinessNumberAsync(
        string entityKind,
        CancellationToken cancellationToken)
    {
        var year = DateTime.UtcNow.Year;
        var sequence = await _repository.AllocateBusinessNumberAsync(entityKind, year, cancellationToken);
        return $"{entityKind}-{year:0000}-{sequence:000000}";
    }

    private Guid RequireUser() =>
        _currentUser.UserId ?? throw new UnauthorizedAccessException("Authentication is required.");

    private void EnsureTechnicianMayActOn(WorkOrder order)
    {
        var roles = _currentUser.Roles;

        if (roles.Contains("Administrator") || roles.Contains("Dispatcher"))
        {
            return;
        }

        if (roles.Contains("Technician") &&
            order.TechnicianId is { } technicianId &&
            _currentUser.UserId == technicianId)
        {
            return;
        }

        throw new ForbiddenOperationException(
            "Only the technician assigned to this work order may perform this action (G15-X11).");
    }

    private static string NormalizeCancellationInitiator(string? initiator)
    {
        var normalized = initiator?.Trim().ToUpperInvariant();
        if (normalized is "SERVICE_CENTER" or "CUSTOMER" or "SYSTEM")
        {
            return normalized;
        }

        throw new ArgumentException("Initiator must be SERVICE_CENTER, CUSTOMER or SYSTEM.", nameof(initiator));
    }

    private static string NormalizeCancellationReasonCode(string? reasonCode)
    {
        var normalized = reasonCode?.Trim().ToUpperInvariant();
        if (normalized is "DUPLICATE" or "NOT_REPAIRABLE" or "CUSTOMER_DECLINED" or "PARTS_UNAVAILABLE" or "OTHER")
        {
            return normalized;
        }

        throw new ArgumentException("Unsupported cancellation reason code.", nameof(reasonCode));
    }

    private static string RequireReason(string? reason)
    {
        var normalized = reason?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ArgumentException("Reason is required.", nameof(reason));
        }

        if (normalized.Length > 1000)
        {
            throw new ArgumentException("Reason must not exceed 1000 characters.", nameof(reason));
        }

        return normalized;
    }

    private async Task AuditStatusTransitionAsync(
        string action,
        string entityType,
        Guid entityId,
        string statusBefore,
        string statusAfter,
        string reason,
        CancellationToken cancellationToken)
    {
        var payload = new
        {
            reason,
            status_before = statusBefore,
            status_after = statusAfter,
            request_id = CurrentRequestId()
        };

        await AuditAsync(
            action,
            entityType,
            entityId,
            JsonSerializer.Serialize(payload, JsonOptions),
            cancellationToken);
    }

    private async Task<string> GetCustomerNameAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var customer = await _repository.GetCustomerAsync(customerId, cancellationToken);
        return customer?.Name ?? string.Empty;
    }

    private async Task AuditAsync(
        string action,
        string entityType,
        Guid entityId,
        string details,
        CancellationToken cancellationToken,
        Guid? actorUserId = null)
    {
        await _repository.AddAuditAsync(
            new AuditLog
            {
                UserId = actorUserId ?? _currentUser.UserId,
                Action = action,
                EntityType = entityType,
                EntityId = entityId,
                Details = details,
                RequestId = CurrentRequestId()
            },
            cancellationToken);
    }

    private static string CurrentRequestId() =>
        Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");

    private async Task<InventoryReservationResult> ReserveInventoryWithRetryAsync(
        InventoryReservationRequest request,
        CancellationToken cancellationToken)
    {
        const int maxAttempts = 3;
        InventoryReservationResult result;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                result = await _inventory.ReserveAsync(request, cancellationToken);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                result = new InventoryReservationResult(
                    request.RequestId,
                    "timeout",
                    null,
                    Array.Empty<InventoryReservationItemResult>(),
                    "1C request timed out.");
            }

            if (!string.Equals(result.Status, "timeout", StringComparison.OrdinalIgnoreCase))
            {
                return result;
            }

            if (attempt >= maxAttempts)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), cancellationToken);
        }

        // The POST may have been processed even though the response was lost. Retrying
        // is safe because requestId/payloadHash are stable; the GET lookup is a
        // best-effort reconciliation by requestId when the transport remains unknown.
        try
        {
            var reconciled = await _inventory.ReconcileAsync(request.RequestId, cancellationToken);
            if (reconciled is not null &&
                (reconciled.Status.ToLowerInvariant() is "reserved" or "partial" or "failed"))
            {
                return new InventoryReservationResult(
                    request.RequestId,
                    reconciled.Status,
                    reconciled.ReservationId,
                    reconciled.Items,
                    reconciled.Error ?? result.Error);
            }
        }
        catch
        {
            // Reconciliation failure keeps the reservation in Timeout (unknown).
        }

        return result;
    }

    private static string ComputeInventoryPayloadHash(
        Guid workOrderId,
        string warehouseId,
        string sku,
        int quantity)
    {
        var payload = JsonSerializer.Serialize(
            new
            {
                workOrderId,
                warehouseId,
                items = new[] { new { sku, quantity } }
            },
            JsonOptions);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        return "sha256:" + hash;
    }

    private async Task EmitAsync(string type, object payload, CancellationToken cancellationToken)
    {
        await _repository.AddOutboxAsync(
            new OutboxEvent
            {
                Type = type,
                Payload = JsonSerializer.Serialize(payload, JsonOptions)
            },
            cancellationToken);
    }

    private sealed record ReservationAttempt(PartReservation Reservation, bool NeedsInventoryCall);

    private sealed record ReservationFinalization(
        PartReservation Reservation,
        string? ReleaseExternalId,
        bool KeepCancelled);

    private sealed record ReservationReleasePreparation(
        ReservationDto Reservation,
        bool NeedsInventoryRelease,
        string? ExternalReservationId);

    private sealed record WorkOrderCancellation(
        WorkOrderDto Order,
        IReadOnlyList<(Guid ReservationId, string ExternalReservationId)> ReleaseTargets);

    public sealed record AddRepairTaskResult(RepairTaskDto Task, bool Replayed);

    public static bool IsStatusPairAllowed(ServiceRequest serviceRequest, WorkOrder workOrder)
    {
        try
        {
            EnsureStatusPairAllowed(serviceRequest, workOrder);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static void EnsureStatusPairAllowed(ServiceRequest serviceRequest, WorkOrder workOrder)
    {
        var allowed = workOrder.Status switch
        {
            WorkOrderStatus.Delivered => serviceRequest.Status is
                ServiceRequestStatus.Resolved or
                ServiceRequestStatus.Closed,
            WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected => serviceRequest.Status is
                ServiceRequestStatus.New or
                ServiceRequestStatus.Triaged or
                ServiceRequestStatus.Rejected or
                ServiceRequestStatus.Closed,
            _ => serviceRequest.Status switch
            {
                ServiceRequestStatus.Accepted => workOrder.Status is
                    WorkOrderStatus.Draft or
                    WorkOrderStatus.Diagnosis or
                    WorkOrderStatus.Approved or
                    WorkOrderStatus.Scheduled ||
                    (workOrder.Status == WorkOrderStatus.WaitingParts && workOrder.StartedAt is null),
                ServiceRequestStatus.WaitingCustomer => workOrder.Status is
                    WorkOrderStatus.AwaitingApproval or
                    WorkOrderStatus.InProgress,
                ServiceRequestStatus.InProgress => workOrder.Status is
                    WorkOrderStatus.InProgress or
                    WorkOrderStatus.WaitingParts or
                    WorkOrderStatus.Rework or
                    WorkOrderStatus.QualityCheck,
                ServiceRequestStatus.WaitingParts => workOrder.Status == WorkOrderStatus.WaitingParts &&
                                                    workOrder.StartedAt is not null,
                ServiceRequestStatus.Resolved => workOrder.Status is
                    WorkOrderStatus.Completed,
                _ => false
            }
        };

        if (!allowed)
        {
            throw new InvalidOperationException(
                $"The ServiceRequest/WorkOrder status pair {serviceRequest.Status}/{workOrder.Status} is not allowed after commit (M2 12.3).");
        }
    }

    private static string ToApiStatus(CustomerStatus status) => status switch
    {
        CustomerStatus.Active => "ACTIVE",
        CustomerStatus.Inactive => "INACTIVE",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown customer status.")
    };

    private static string ToApiStatus(AssetStatus status) => status switch
    {
        AssetStatus.Active => "ACTIVE",
        AssetStatus.OutOfService => "OUT_OF_SERVICE",
        AssetStatus.Retired => "RETIRED",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown asset status.")
    };

    private CustomerDto Map(Customer customer)
    {
        var unmasked = PiiPolicy.CanViewUnmaskedPii(_currentUser.Roles);
        return new CustomerDto(
            customer.Id,
            customer.BranchId,
            customer.Name,
            unmasked ? customer.ContactPerson : PiiMasker.MaskName(customer.ContactPerson),
            unmasked ? customer.Phone : PiiMasker.MaskPhone(customer.Phone),
            unmasked ? customer.Email : PiiMasker.MaskEmail(customer.Email),
            unmasked ? customer.Address : PiiMasker.MaskAddress(customer.Address),
            ToApiStatus(customer.Status),
            customer.Kind.ToString(),
            customer.ArchivedAt,
            customer.ArchivedBy,
            customer.ArchiveReason,
            customer.CreatedAt,
            customer.AnonymizedAt,
            customer.AnonymizedBy);
    }

    private ContactDto Map(CustomerContact contact)
    {
        var unmasked = PiiPolicy.CanViewUnmaskedPii(_currentUser.Roles);
        return new ContactDto(
            contact.Id,
            contact.CustomerId,
            unmasked ? contact.FullName : PiiMasker.MaskName(contact.FullName),
            unmasked ? contact.Email : PiiMasker.MaskEmail(contact.Email),
            unmasked ? contact.Phone : PiiMasker.MaskPhone(contact.Phone),
            contact.Position,
            contact.IsPrimary,
            contact.Status,
            contact.CreatedAt);
    }

    private static AssetDto Map(Asset asset, string? customerName = null) =>
        new(
            asset.Id,
            asset.CustomerId,
            customerName ?? asset.Customer?.Name ?? string.Empty,
            asset.EquipmentModelId,
            asset.Name,
            asset.Manufacturer,
            asset.ModelName,
            asset.SerialNumber,
            asset.PurchasedOn,
            asset.WarrantyUntil,
            asset.Location,
            asset.Specifications,
            ToApiStatus(asset.Status),
            asset.InventoryNumber,
            asset.ArchivedAt,
            asset.ArchivedBy,
            asset.ArchiveReason,
            asset.CreatedAt);

    private static ServiceRequestDto Map(
        ServiceRequest request,
        string? customerName = null,
        string? assetName = null) =>
        new(
            request.Id,
            request.Number,
            request.CustomerId,
            customerName ?? request.Customer?.Name ?? string.Empty,
            request.AssetId,
            assetName ?? request.Asset?.Name ?? string.Empty,
            request.Description,
            request.Priority.ToString(),
            request.Status.ToString(),
            request.CreatedByUserId,
            request.DispatcherId,
            request.CreatedAt,
            request.UpdatedAt,
            request.CustomerContactId,
            request.ClosedAt,
            request.ClosedReason,
            request.ReopenedReason);

    private static WorkOrderDto Map(WorkOrder order, ServiceRequest? request = null)
    {
        var linkedRequest = request ?? order.ServiceRequest;
        return new WorkOrderDto(
            order.Id,
            order.Number,
            order.ServiceRequestId,
            linkedRequest?.Number ?? string.Empty,
            linkedRequest?.Customer?.Name ?? string.Empty,
            linkedRequest?.Asset?.Name ?? string.Empty,
            order.TechnicianId,
            order.TechnicianName,
            order.Status.ToString(),
            order.ScheduledAt,
            order.StartedAt,
            order.CompletedAt,
            order.Diagnosis,
            order.RepairResult,
            order.WarrantyDays,
            order.LaborCost,
            order.PartsCost,
            order.TotalCost,
            order.EstimateDecision.ToString(),
            order.CancelInitiator,
            order.CancelReasonCode,
            order.CancelReason,
            order.CancelledBy,
            order.CancelledAt,
            order.CreatedAt,
            order.ReworkReason);
    }

    private static PartDto Map(Part part) =>
        new(part.Id, part.Sku, part.Name, part.Unit, part.UnitPrice, part.IsActive);

    private static ReservationDto Map(PartReservation reservation, Part? part = null)
    {
        var linkedPart = part ?? reservation.Part;
        return new ReservationDto(
            reservation.Id,
            reservation.WorkOrderId,
            reservation.PartId,
            linkedPart?.Sku ?? string.Empty,
            linkedPart?.Name ?? string.Empty,
            reservation.Quantity,
            reservation.Status.ToString(),
            reservation.ExternalReservationId,
            reservation.FailureReason,
            reservation.CreatedAt);
    }
}
