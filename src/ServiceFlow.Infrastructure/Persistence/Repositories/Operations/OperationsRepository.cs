using Microsoft.EntityFrameworkCore;
using ServiceFlow.Application.Operations;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.Infrastructure.Persistence.Repositories.Operations;

public sealed class OperationsRepository : IOperationsRepository
{
    private readonly ServiceFlowDbContext _dbContext;

    public OperationsRepository(ServiceFlowDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<Guid?> GetUserBranchAsync(Guid userId, CancellationToken cancellationToken) =>
        _dbContext.Users
            .Where(user => user.Id == userId)
            .Select(user => user.BranchId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetAccessibleBranchIdsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var branchIds = new HashSet<Guid>();

        var homeBranchId = await _dbContext.Users
            .Where(user => user.Id == userId)
            .Select(user => user.BranchId)
            .SingleOrDefaultAsync(cancellationToken);

        if (homeBranchId is { } home)
        {
            branchIds.Add(home);
        }

        var accessRows = await _dbContext.UserBranchAccess
            .Where(access => access.UserId == userId)
            .Select(access => access.BranchId)
            .ToListAsync(cancellationToken);

        foreach (var branchId in accessRows)
        {
            branchIds.Add(branchId);
        }

        return branchIds.ToList();
    }

    public async Task<long> AllocateBusinessNumberAsync(
        string entityKind,
        int year,
        CancellationToken cancellationToken)
    {
        await foreach (var value in _dbContext.Database
            .SqlQuery<long>(
                $"""
                INSERT INTO business_number_sequences (entity_kind, year, last_value)
                VALUES ({entityKind}, {year}, 1)
                ON CONFLICT (entity_kind, year)
                DO UPDATE SET last_value = business_number_sequences.last_value + 1
                RETURNING last_value AS "Value"
                """)
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken))
        {
            return value;
        }

        throw new InvalidOperationException("Business number allocation returned no value.");
    }

    public Task<bool> HasCustomerMembershipAsync(
        Guid customerId,
        Guid userId,
        CancellationToken cancellationToken) =>
        _dbContext.CustomerUserAccounts.AnyAsync(
            item => item.CustomerId == customerId && item.UserId == userId,
            cancellationToken);

    public async Task<IReadOnlyList<Customer>> GetCustomersAsync(
        string? search,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Customers.AsNoTracking();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(customer => scopedBranchIds.Contains(customer.BranchId));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(customer =>
                EF.Functions.ILike(customer.Name, pattern) ||
                EF.Functions.ILike(customer.ContactPerson, pattern) ||
                EF.Functions.ILike(customer.Email, pattern));
        }

        return await query
            .OrderBy(customer => customer.Name)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<Customer?> GetCustomerAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.Customers.SingleOrDefaultAsync(customer => customer.Id == id, cancellationToken);

    public async Task<Customer?> LockCustomerAsync(Guid id, CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers
            .FromSqlInterpolated($"SELECT * FROM customers WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (customer is not null)
        {
            await _dbContext.Entry(customer).ReloadAsync(cancellationToken);
        }

        return customer;
    }

    public Task LockCustomerAssetsAsync(Guid customerId, CancellationToken cancellationToken) =>
        _dbContext.Assets
            .FromSqlInterpolated($"SELECT * FROM assets WHERE customer_id = {customerId} FOR UPDATE")
            .ToListAsync(cancellationToken);

    public async Task AddCustomerAsync(Customer customer, CancellationToken cancellationToken) =>
        await _dbContext.Customers.AddAsync(customer, cancellationToken);

    public async Task AddAttachmentAsync(Attachment attachment, CancellationToken cancellationToken) =>
        await _dbContext.Attachments.AddAsync(attachment, cancellationToken);

    public Task<Attachment?> GetAttachmentAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.Attachments
            .AsNoTracking()
            .SingleOrDefaultAsync(attachment => attachment.Id == id, cancellationToken);

    public async Task<Attachment?> LockAttachmentAsync(Guid id, CancellationToken cancellationToken)
    {
        var attachment = await _dbContext.Attachments
            .FromSqlInterpolated($"SELECT * FROM attachments WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (attachment is not null)
        {
            await _dbContext.Entry(attachment).ReloadAsync(cancellationToken);
        }

        return attachment;
    }

    public async Task<IReadOnlyList<Attachment>> GetAttachmentsAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken) =>
        await _dbContext.Attachments
            .AsNoTracking()
            .Where(attachment => attachment.EntityType == entityType && attachment.EntityId == entityId)
            .OrderBy(attachment => attachment.CreatedAt)
            .ThenBy(attachment => attachment.Id)
            .ToListAsync(cancellationToken);

    public Task RemoveAttachmentAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        _dbContext.Attachments.Remove(attachment);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<CustomerContact>> GetContactsAsync(
        Guid customerId,
        CancellationToken cancellationToken) =>
        await _dbContext.CustomerContacts
            .Where(contact => contact.CustomerId == customerId)
            .OrderByDescending(contact => contact.IsPrimary)
            .ThenBy(contact => contact.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<CustomerContact?> GetContactAsync(
        Guid customerId,
        Guid contactId,
        CancellationToken cancellationToken) =>
        _dbContext.CustomerContacts.SingleOrDefaultAsync(
            contact => contact.CustomerId == customerId && contact.Id == contactId,
            cancellationToken);

    public async Task AddContactAsync(CustomerContact contact, CancellationToken cancellationToken) =>
        await _dbContext.CustomerContacts.AddAsync(contact, cancellationToken);

    public Task ClearPrimaryContactsAsync(
        Guid customerId,
        Guid? exceptContactId,
        CancellationToken cancellationToken) =>
        _dbContext.CustomerContacts
            .Where(contact => contact.CustomerId == customerId &&
                              contact.IsPrimary &&
                              (exceptContactId == null || contact.Id != exceptContactId))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(contact => contact.IsPrimary, false),
                cancellationToken);

    public async Task<bool> HasActiveCustomerWorkAsync(Guid customerId, CancellationToken cancellationToken) =>
        await _dbContext.ServiceRequests.AnyAsync(
            request => request.CustomerId == customerId &&
                       request.Status != ServiceRequestStatus.Closed &&
                       request.Status != ServiceRequestStatus.Rejected,
            cancellationToken) ||
        await _dbContext.WorkOrders.AnyAsync(
            workOrder => _dbContext.ServiceRequests.Any(
                             request => request.Id == workOrder.ServiceRequestId &&
                                        request.CustomerId == customerId) &&
                         workOrder.Status != WorkOrderStatus.Delivered &&
                         workOrder.Status != WorkOrderStatus.Cancelled &&
                         workOrder.Status != WorkOrderStatus.Rejected,
            cancellationToken);

    public Task<bool> HasNonRetiredCustomerAssetsAsync(Guid customerId, CancellationToken cancellationToken) =>
        _dbContext.Assets.AnyAsync(
            asset => asset.CustomerId == customerId && asset.Status != AssetStatus.Retired,
            cancellationToken);

    public async Task<IReadOnlyList<Asset>> GetAssetsAsync(
        Guid? customerId,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Assets
            .AsNoTracking()
            .Include(asset => asset.Customer)
            .AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(asset => scopedBranchIds.Contains(asset.Customer!.BranchId));
        }

        if (customerId is { } id)
        {
            query = query.Where(asset => asset.CustomerId == id);
        }

        return await query
            .OrderBy(asset => asset.Name)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<Asset?> GetAssetAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.Assets
            .Include(asset => asset.Customer)
            .SingleOrDefaultAsync(asset => asset.Id == id, cancellationToken);

    public async Task<Asset?> LockAssetAsync(Guid id, CancellationToken cancellationToken)
    {
        var asset = await _dbContext.Assets
            .FromSqlInterpolated($"SELECT * FROM assets WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (asset is not null)
        {
            // Raw SQL obtains the row lock; Reload refreshes a previously tracked instance
            // after the lock has been granted, preventing a stale pre-lock snapshot from
            // being used by the caller.
            await _dbContext.Entry(asset).ReloadAsync(cancellationToken);
        }

        return asset;
    }

    public async Task<EquipmentModelSelection?> LockEquipmentModelAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var model = await _dbContext.EquipmentModels
            .FromSqlInterpolated($"SELECT * FROM equipment_models WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        return model is null
            ? null
            : new EquipmentModelSelection(model.Id, model.CategoryId, model.IsActive);
    }

    public async Task<bool> IsCategoryChainActiveAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        var current = categoryId;
        var visited = new HashSet<Guid>();

        while (true)
        {
            if (!visited.Add(current))
            {
                return false;
            }

            var category = await _dbContext.EquipmentCategories
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == current, cancellationToken);

            if (category is null || !category.IsActive)
            {
                return false;
            }

            if (category.ParentId is null)
            {
                return true;
            }

            current = category.ParentId.Value;
        }
    }

    public async Task<bool> HasActiveAssetWorkAsync(Guid assetId, CancellationToken cancellationToken) =>
        await _dbContext.ServiceRequests.AnyAsync(
            request => request.AssetId == assetId &&
                       request.Status != ServiceRequestStatus.Closed &&
                       request.Status != ServiceRequestStatus.Rejected,
            cancellationToken) ||
        await _dbContext.WorkOrders.AnyAsync(
            workOrder => _dbContext.ServiceRequests.Any(
                             request => request.Id == workOrder.ServiceRequestId &&
                                        request.AssetId == assetId) &&
                         workOrder.Status != WorkOrderStatus.Delivered &&
                         workOrder.Status != WorkOrderStatus.Cancelled &&
                         workOrder.Status != WorkOrderStatus.Rejected,
            cancellationToken);

    public async Task AddAssetAsync(Asset asset, CancellationToken cancellationToken) =>
        await _dbContext.Assets.AddAsync(asset, cancellationToken);

    public async Task<IReadOnlyList<ServiceRequest>> GetServiceRequestsAsync(
        string? status,
        string? search,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.ServiceRequests
            .AsNoTracking()
            .Include(request => request.Customer)
            .Include(request => request.Asset)
            .AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(request => scopedBranchIds.Contains(request.BranchId));
        }

        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<ServiceRequestStatus>(status, true, out var parsed))
        {
            query = query.Where(request => request.Status == parsed);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim().ToLowerInvariant() + "%";
            query = query.Where(request =>
                EF.Functions.Like(request.Number.ToLower(), pattern) ||
                EF.Functions.Like(request.Description.ToLower(), pattern));
        }

        return await query
            .OrderByDescending(request => request.CreatedAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<Guid?> GetWorkOrderServiceRequestIdAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.WorkOrders
            .AsNoTracking()
            .Where(order => order.Id == id)
            .Select(order => (Guid?)order.ServiceRequestId)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetWorkOrderBranchIdAsync(
        Guid workOrderId,
        CancellationToken cancellationToken) =>
        _dbContext.WorkOrders
            .AsNoTracking()
            .Where(order => order.Id == workOrderId)
            .Select(order => (Guid?)order.ServiceRequest!.BranchId)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetServiceRequestCustomerIdAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.ServiceRequests
            .Where(request => request.Id == id)
            .Select(request => (Guid?)request.CustomerId)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<ServiceRequest?> GetServiceRequestAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.ServiceRequests
            .Include(request => request.Customer)
            .Include(request => request.Asset)
            .SingleOrDefaultAsync(request => request.Id == id, cancellationToken);

    public async Task<ServiceRequest?> LockServiceRequestAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var request = await _dbContext.ServiceRequests
            .FromSqlInterpolated($"SELECT * FROM service_requests WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (request is null)
        {
            return null;
        }

        await _dbContext.Entry(request).ReloadAsync(cancellationToken);
        await _dbContext.Entry(request).Reference(item => item.Customer).LoadAsync(cancellationToken);
        await _dbContext.Entry(request).Reference(item => item.Asset).LoadAsync(cancellationToken);
        return request;
    }

    public Task<bool> HasActiveWorkOrderAsync(
        Guid serviceRequestId,
        CancellationToken cancellationToken) =>
        _dbContext.WorkOrders.AnyAsync(
            order => order.ServiceRequestId == serviceRequestId &&
                     order.Status != WorkOrderStatus.Delivered &&
                     order.Status != WorkOrderStatus.Cancelled &&
                     order.Status != WorkOrderStatus.Rejected,
            cancellationToken);

    public Task<bool> HasAssignedActiveWorkOrderAsync(
        Guid serviceRequestId,
        CancellationToken cancellationToken) =>
        _dbContext.WorkOrders.AnyAsync(
            order => order.ServiceRequestId == serviceRequestId &&
                     order.TechnicianId != null &&
                     order.Status != WorkOrderStatus.Delivered &&
                     order.Status != WorkOrderStatus.Cancelled &&
                     order.Status != WorkOrderStatus.Rejected,
            cancellationToken);

    public async Task<TechnicianAssignmentCandidate?> GetAvailableTechnicianAsync(
        Guid technicianId,
        Guid branchId,
        CancellationToken cancellationToken)
    {
        var branchIsActive = await _dbContext.Branches.AnyAsync(
            branch => branch.Id == branchId && branch.IsActive,
            cancellationToken);

        if (!branchIsActive)
        {
            return null;
        }

        return await (
                from user in _dbContext.Users
                join userRole in _dbContext.UserRoles on user.Id equals userRole.UserId
                join role in _dbContext.Roles on userRole.RoleId equals role.Id
                where user.Id == technicianId
                      && user.Status == "ACTIVE"
                      && role.Code == "TECHNICIAN"
                      && (user.BranchId == branchId ||
                          _dbContext.UserBranchAccess.Any(access =>
                              access.UserId == user.Id && access.BranchId == branchId))
                select new TechnicianAssignmentCandidate(user.Id, user.DisplayName))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TechnicianSummary>> GetTechniciansAsync(
        Guid? branchId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query =
            from user in _dbContext.Users
            join userRole in _dbContext.UserRoles on user.Id equals userRole.UserId
            join role in _dbContext.Roles on userRole.RoleId equals role.Id
            where user.Status == "ACTIVE" && role.Code == "TECHNICIAN"
            select new { user.Id, user.DisplayName, user.BranchId };

        if (branchId is { } id)
        {
            query = query.Where(item =>
                item.BranchId == id ||
                _dbContext.UserBranchAccess.Any(access =>
                    access.UserId == item.Id && access.BranchId == id));
        }

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(item =>
                (item.BranchId != null && scopedBranchIds.Contains(item.BranchId.Value)) ||
                _dbContext.UserBranchAccess.Any(access =>
                    access.UserId == item.Id && scopedBranchIds.Contains(access.BranchId)));
        }

        return await query
            .OrderBy(item => item.DisplayName)
            .Select(item => new TechnicianSummary(item.Id, item.DisplayName, item.BranchId))
            .ToListAsync(cancellationToken);
    }

    public async Task AddServiceRequestAsync(
        ServiceRequest request,
        CancellationToken cancellationToken) =>
        await _dbContext.ServiceRequests.AddAsync(request, cancellationToken);

    public Task<int> CountServiceRequestsAsync(CancellationToken cancellationToken) =>
        _dbContext.ServiceRequests.CountAsync(cancellationToken);

    public Task<int> CountWorkOrdersAsync(CancellationToken cancellationToken) =>
        _dbContext.WorkOrders.CountAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkOrder>> GetWorkOrdersAsync(
        string? status,
        int skip,
        int take,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.WorkOrders
            .AsNoTracking()
            .Include(order => order.ServiceRequest)!.ThenInclude(request => request!.Customer)
            .Include(order => order.ServiceRequest)!.ThenInclude(request => request!.Asset)
            .AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(order => scopedBranchIds.Contains(order.ServiceRequest!.BranchId));
        }

        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<WorkOrderStatus>(status, true, out var parsed))
        {
            query = query.Where(order => order.Status == parsed);
        }

        return await query
            .OrderByDescending(order => order.CreatedAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<WorkOrder?> GetWorkOrderAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.WorkOrders
            .Include(order => order.ServiceRequest)!.ThenInclude(request => request!.Customer)
            .Include(order => order.ServiceRequest)!.ThenInclude(request => request!.Asset)
            .SingleOrDefaultAsync(order => order.Id == id, cancellationToken);

    public async Task<WorkOrder?> LockWorkOrderAsync(Guid id, CancellationToken cancellationToken)
    {
        var order = await _dbContext.WorkOrders
            .FromSqlInterpolated($"SELECT * FROM work_orders WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (order is null)
        {
            return null;
        }

        await _dbContext.Entry(order).ReloadAsync(cancellationToken);

        if (order.ServiceRequest is null)
        {
            await _dbContext.Entry(order).Reference(item => item.ServiceRequest).LoadAsync(cancellationToken);
        }

        if (order.ServiceRequest is { } request)
        {
            await _dbContext.Entry(request).Reference(item => item.Customer).LoadAsync(cancellationToken);
            await _dbContext.Entry(request).Reference(item => item.Asset).LoadAsync(cancellationToken);
        }

        return order;
    }

    public async Task AddWorkOrderAsync(WorkOrder workOrder, CancellationToken cancellationToken) =>
        await _dbContext.WorkOrders.AddAsync(workOrder, cancellationToken);

    public Task AddWorkOrderPartsCostAsync(
        Guid workOrderId,
        decimal amount,
        CancellationToken cancellationToken) =>
        _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE work_orders SET parts_cost = parts_cost + {amount}, updated_at = clock_timestamp() WHERE id = {workOrderId}",
            cancellationToken);

    public async Task<IReadOnlyList<Estimate>> GetEstimatesAsync(
        Guid workOrderId,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Estimates
            .AsNoTracking()
            .AsQueryable();

        if (workOrderId != Guid.Empty)
        {
            query = query.Where(estimate => estimate.WorkOrderId == workOrderId);
        }

        var estimates = await query
            .OrderBy(estimate => estimate.WorkOrderId)
            .ThenByDescending(estimate => estimate.Version)
            .ToListAsync(cancellationToken);

        if (estimates.Count == 0)
        {
            return estimates;
        }

        var ids = estimates.Select(estimate => estimate.Id).ToArray();
        var items = await _dbContext.EstimateItems
            .AsNoTracking()
            .Where(item => ids.Contains(item.EstimateId))
            .ToListAsync(cancellationToken);
        var byEstimate = items.ToLookup(item => item.EstimateId);

        foreach (var estimate in estimates)
        {
            estimate.HydrateItems(byEstimate[estimate.Id]);
        }

        return estimates;
    }

    public async Task<Estimate?> GetEstimateAsync(Guid id, CancellationToken cancellationToken)
    {
        var estimate = await _dbContext.Estimates
            .AsNoTracking()
            .SingleOrDefaultAsync(estimate => estimate.Id == id, cancellationToken);

        if (estimate is null)
        {
            return null;
        }

        var items = await _dbContext.EstimateItems
            .AsNoTracking()
            .Where(item => item.EstimateId == id)
            .ToListAsync(cancellationToken);
        estimate.HydrateItems(items);
        return estimate;
    }

    public async Task<Estimate?> LockEstimateAsync(Guid id, CancellationToken cancellationToken)
    {
        var tracked = await _dbContext.Estimates
            .FromSqlInterpolated($"SELECT * FROM estimates WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (tracked is null)
        {
            return null;
        }

        var items = await _dbContext.EstimateItems
            .Where(item => item.EstimateId == id)
            .ToListAsync(cancellationToken);
        tracked.HydrateItems(items);
        return tracked;
    }

    public Task<int> GetNextEstimateVersionAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        _dbContext.Estimates
            .Where(estimate => estimate.WorkOrderId == workOrderId)
            .Select(estimate => (int?)estimate.Version)
            .MaxAsync(cancellationToken)
            .ContinueWith(task => (task.Result ?? 0) + 1, cancellationToken, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    public Task<bool> HasApprovedEstimateAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        _dbContext.Estimates.AnyAsync(
            estimate => estimate.WorkOrderId == workOrderId && estimate.Status == EstimateStatus.Approved,
            cancellationToken);

    public Task<bool> PartExistsAsync(Guid partId, CancellationToken cancellationToken) =>
        _dbContext.Parts.AnyAsync(part => part.Id == partId, cancellationToken);

    public Task<int> UpdateEstimateTotalsAsync(
        Guid estimateId,
        decimal laborTotal,
        decimal partsTotal,
        decimal extraTotal,
        decimal total,
        decimal taxRate,
        decimal taxAmount,
        decimal totalWithTax,
        CancellationToken cancellationToken) =>
        _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE estimates SET labor_total = {laborTotal}, parts_total = {partsTotal}, extra_total = {extraTotal}, total = {total}, tax_rate = {taxRate}, tax_amount = {taxAmount}, total_with_tax = {totalWithTax} WHERE id = {estimateId}",
            cancellationToken);

    public async Task AddEstimateAsync(Estimate estimate, CancellationToken cancellationToken) =>
        await _dbContext.Estimates.AddAsync(estimate, cancellationToken);

    public async Task<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(
        Guid workOrderId,
        CancellationToken cancellationToken) =>
        await _dbContext.Diagnostics
            .AsNoTracking()
            .Where(diagnostic => diagnostic.WorkOrderId == workOrderId)
            .OrderByDescending(diagnostic => diagnostic.CreatedAt)
            .ThenBy(diagnostic => diagnostic.Id)
            .ToListAsync(cancellationToken);

    public async Task<Diagnostic?> GetDiagnosticAsync(Guid id, CancellationToken cancellationToken) =>
        await _dbContext.Diagnostics
            .AsNoTracking()
            .SingleOrDefaultAsync(diagnostic => diagnostic.Id == id, cancellationToken);

    public async Task<Diagnostic?> LockDiagnosticAsync(Guid id, CancellationToken cancellationToken)
    {
        var tracked = await _dbContext.Diagnostics
            .FromSqlInterpolated($"SELECT * FROM diagnostics WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (tracked is null)
        {
            return null;
        }

        await _dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public async Task<Diagnostic?> GetFinalDiagnosticAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        await _dbContext.Diagnostics
            .AsNoTracking()
            .SingleOrDefaultAsync(
                diagnostic => diagnostic.WorkOrderId == workOrderId && diagnostic.IsFinal,
                cancellationToken);

    public Task<bool> HasFinalDiagnosticAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        _dbContext.Diagnostics.AnyAsync(
            diagnostic => diagnostic.WorkOrderId == workOrderId && diagnostic.IsFinal,
            cancellationToken);

    public async Task AddDiagnosticAsync(Diagnostic diagnostic, CancellationToken cancellationToken) =>
        await _dbContext.Diagnostics.AddAsync(diagnostic, cancellationToken);

    public async Task<IReadOnlyList<Appointment>> GetAppointmentsAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Appointments
            .AsNoTracking()
            .AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(appointment =>
                _dbContext.WorkOrders.Any(order =>
                    order.Id == appointment.WorkOrderId &&
                    scopedBranchIds.Contains(order.ServiceRequest!.BranchId)));
        }

        if (workOrderId is { } id && id != Guid.Empty)
        {
            query = query.Where(appointment => appointment.WorkOrderId == id);
        }

        return await query
            .OrderBy(appointment => appointment.StartsAt)
            .ThenBy(appointment => appointment.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<Appointment?> GetAppointmentAsync(Guid id, CancellationToken cancellationToken) =>
        await _dbContext.Appointments
            .AsNoTracking()
            .SingleOrDefaultAsync(appointment => appointment.Id == id, cancellationToken);

    public async Task<Appointment?> LockAppointmentAsync(Guid id, CancellationToken cancellationToken)
    {
        var tracked = await _dbContext.Appointments
            .FromSqlInterpolated($"SELECT * FROM appointments WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (tracked is null)
        {
            return null;
        }

        await _dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public async Task LockTechnicianScheduleAsync(Guid technicianId, CancellationToken cancellationToken)
    {
        // Serializes appointment checks for one technician across different work orders.
        // The row lock is held until the surrounding transaction commits, so the
        // buffer check and insert cannot race between concurrent requests.
        _ = await _dbContext.Users
            .FromSqlInterpolated($"SELECT * FROM users WHERE id = {technicianId} FOR UPDATE")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<bool> HasOverlappingAppointmentsAsync(
        Guid technicianId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        Guid? excludeAppointmentId,
        CancellationToken cancellationToken) =>
        _dbContext.Appointments.AnyAsync(
            appointment =>
                appointment.TechnicianId == technicianId &&
                appointment.Status != AppointmentStatus.Cancelled &&
                appointment.StartsAt < endsAt &&
                appointment.EndsAt > startsAt &&
                (excludeAppointmentId == null || appointment.Id != excludeAppointmentId),
            cancellationToken);

    public async Task AddAppointmentAsync(Appointment appointment, CancellationToken cancellationToken) =>
        await _dbContext.Appointments.AddAsync(appointment, cancellationToken);

    public async Task<IReadOnlyList<Notification>> GetNotificationsAsync(
        Guid userId,
        bool? unreadOnly,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.UserId == userId);

        if (unreadOnly == true)
        {
            query = query.Where(notification => notification.ReadAt == null);
        }

        return await query
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<Notification?> GetNotificationAsync(Guid id, CancellationToken cancellationToken) =>
        await _dbContext.Notifications
            .AsNoTracking()
            .SingleOrDefaultAsync(notification => notification.Id == id, cancellationToken);

    public async Task<Notification?> LockNotificationAsync(Guid id, CancellationToken cancellationToken)
    {
        var tracked = await _dbContext.Notifications
            .FromSqlInterpolated($"SELECT * FROM notifications WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (tracked is null)
        {
            return null;
        }

        await _dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public async Task AddNotificationAsync(Notification notification, CancellationToken cancellationToken) =>
        await _dbContext.Notifications.AddAsync(notification, cancellationToken);

    public async Task<IReadOnlyList<WorkLog>> GetWorkLogsAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.WorkLogs
            .AsNoTracking()
            .AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(workLog =>
                _dbContext.WorkOrders.Any(order =>
                    order.Id == workLog.WorkOrderId &&
                    scopedBranchIds.Contains(order.ServiceRequest!.BranchId)));
        }

        if (workOrderId is { } id && id != Guid.Empty)
        {
            query = query.Where(workLog => workLog.WorkOrderId == id);
        }

        return await query
            .OrderByDescending(workLog => workLog.StartedAt)
            .ThenBy(workLog => workLog.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<WorkLog?> GetWorkLogAsync(Guid id, CancellationToken cancellationToken) =>
        await _dbContext.WorkLogs
            .AsNoTracking()
            .SingleOrDefaultAsync(workLog => workLog.Id == id, cancellationToken);

    public Task<bool> HasOpenWorkLogAsync(
        Guid workOrderId,
        Guid technicianId,
        CancellationToken cancellationToken) =>
        _dbContext.WorkLogs.AnyAsync(
            workLog => workLog.WorkOrderId == workOrderId &&
                       workLog.TechnicianId == technicianId &&
                       workLog.EndedAt == null,
            cancellationToken);

    public async Task<WorkLog?> LockOpenWorkLogAsync(
        Guid workOrderId,
        Guid technicianId,
        CancellationToken cancellationToken)
    {
        var tracked = await _dbContext.WorkLogs
            .FromSqlInterpolated(
                $"SELECT * FROM work_logs WHERE work_order_id = {workOrderId} AND technician_id = {technicianId} AND ended_at IS NULL FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (tracked is null)
        {
            return null;
        }

        await _dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public async Task AddWorkLogAsync(WorkLog workLog, CancellationToken cancellationToken) =>
        await _dbContext.WorkLogs.AddAsync(workLog, cancellationToken);

    public async Task<IReadOnlyList<RepairTask>> GetRepairTasksAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.RepairTasks
            .AsNoTracking()
            .AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(task =>
                _dbContext.WorkOrders.Any(order =>
                    order.Id == task.WorkOrderId &&
                    scopedBranchIds.Contains(order.ServiceRequest!.BranchId)));
        }

        if (workOrderId is { } id && id != Guid.Empty)
        {
            query = query.Where(task => task.WorkOrderId == id);
        }

        return await query
            .OrderBy(task => task.CreatedAt)
            .ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<RepairTask?> GetRepairTaskAsync(Guid id, CancellationToken cancellationToken) =>
        await _dbContext.RepairTasks
            .AsNoTracking()
            .SingleOrDefaultAsync(task => task.Id == id, cancellationToken);

    public async Task<RepairTask?> LockRepairTaskAsync(Guid id, CancellationToken cancellationToken)
    {
        var tracked = await _dbContext.RepairTasks
            .FromSqlInterpolated($"SELECT * FROM repair_tasks WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (tracked is null)
        {
            return null;
        }

        await _dbContext.Entry(tracked).ReloadAsync(cancellationToken);
        return tracked;
    }

    public async Task<RepairTask?> GetRepairTaskByClientKeyAsync(
        Guid workOrderId,
        string clientKey,
        CancellationToken cancellationToken) =>
        await _dbContext.RepairTasks
            .AsNoTracking()
            .SingleOrDefaultAsync(
                task => task.WorkOrderId == workOrderId && task.ClientKey == clientKey,
                cancellationToken);

    public Task<bool> HasOpenRepairTasksAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        _dbContext.RepairTasks.AnyAsync(
            task => task.WorkOrderId == workOrderId &&
                    (task.Status == RepairTaskStatus.Planned || task.Status == RepairTaskStatus.InProgress),
            cancellationToken);

    public async Task<IReadOnlyList<RepairTask>> LockOpenRepairTasksAsync(
        Guid workOrderId,
        CancellationToken cancellationToken) =>
        await _dbContext.RepairTasks
            .FromSqlInterpolated(
                $"SELECT * FROM repair_tasks WHERE work_order_id = {workOrderId} AND status IN ('PLANNED','IN_PROGRESS') ORDER BY created_at, id FOR UPDATE")
            .ToListAsync(cancellationToken);

    public async Task AddRepairTaskAsync(RepairTask repairTask, CancellationToken cancellationToken) =>
        await _dbContext.RepairTasks.AddAsync(repairTask, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetCustomerAccountUserIdsAsync(
        Guid customerId,
        CancellationToken cancellationToken) =>
        await _dbContext.CustomerUserAccounts
            .AsNoTracking()
            .Where(account => account.CustomerId == customerId)
            .Select(account => account.UserId)
            .ToListAsync(cancellationToken);

    public async Task AddEstimateItemAsync(EstimateItem item, CancellationToken cancellationToken) =>
        await _dbContext.EstimateItems.AddAsync(item, cancellationToken);

    public Task RemoveEstimateItemAsync(EstimateItem item, CancellationToken cancellationToken)
    {
        _dbContext.EstimateItems.Remove(item);
        return Task.CompletedTask;
    }

    public Task<int> CountWorkOrdersByStatusAsync(
        WorkOrderStatus status,
        CancellationToken cancellationToken) =>
        _dbContext.WorkOrders.CountAsync(order => order.Status == status, cancellationToken);

    public async Task<IReadOnlyList<Part>> GetPartsAsync(CancellationToken cancellationToken) =>
        await _dbContext.Parts
            .AsNoTracking()
            .OrderBy(part => part.Sku)
            .ToListAsync(cancellationToken);

    public Task<Part?> GetPartAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.Parts.SingleOrDefaultAsync(part => part.Id == id, cancellationToken);

    public async Task AddPartAsync(Part part, CancellationToken cancellationToken) =>
        await _dbContext.Parts.AddAsync(part, cancellationToken);

    public async Task<IReadOnlyList<PartReservation>> GetReservationsAsync(
        Guid? workOrderId,
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.PartReservations
            .AsNoTracking()
            .Include(reservation => reservation.Part)
            .AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            query = query.Where(reservation =>
                _dbContext.WorkOrders.Any(order =>
                    order.Id == reservation.WorkOrderId &&
                    scopedBranchIds.Contains(order.ServiceRequest!.BranchId)));
        }

        if (workOrderId is { } id)
        {
            query = query.Where(reservation => reservation.WorkOrderId == id);
        }

        return await query
            .OrderByDescending(reservation => reservation.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<PartReservation?> GetReservationAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.PartReservations
            .Include(reservation => reservation.Part)
            .SingleOrDefaultAsync(reservation => reservation.Id == id, cancellationToken);

    public async Task<PartReservation?> GetReservationForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var reservation = await _dbContext.PartReservations
            .FromSqlInterpolated($"SELECT * FROM part_reservations WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (reservation is not null)
        {
            await _dbContext.Entry(reservation).ReloadAsync(cancellationToken);
        }

        return reservation;
    }

    public Task<PartReservation?> GetReservationForWorkOrderPartAsync(
        Guid workOrderId,
        Guid partId,
        CancellationToken cancellationToken) =>
        _dbContext.PartReservations
            .AsNoTracking()
            .Include(reservation => reservation.Part)
            .Where(reservation => reservation.WorkOrderId == workOrderId && reservation.PartId == partId)
            .OrderByDescending(reservation => reservation.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<PartReservation?> GetReservationForWorkOrderPartForUpdateAsync(
        Guid workOrderId,
        Guid partId,
        CancellationToken cancellationToken)
    {
        var reservations = await _dbContext.PartReservations
            .FromSqlInterpolated(
                $"SELECT * FROM part_reservations WHERE work_order_id = {workOrderId} AND part_id = {partId} ORDER BY created_at DESC, id DESC LIMIT 1 FOR UPDATE")
            .ToListAsync(cancellationToken);

        return reservations.FirstOrDefault();
    }

    public async Task<IReadOnlyList<PartReservation>> LockReservationsForWorkOrderAsync(
        Guid workOrderId,
        CancellationToken cancellationToken) =>
        await _dbContext.PartReservations
            .FromSqlInterpolated(
                $"SELECT * FROM part_reservations WHERE work_order_id = {workOrderId} ORDER BY created_at, id FOR UPDATE")
            .ToListAsync(cancellationToken);

    public async Task AddReservationAsync(
        PartReservation reservation,
        CancellationToken cancellationToken) =>
        await _dbContext.PartReservations.AddAsync(reservation, cancellationToken);

    public async Task<IReadOnlyList<AuditLog>> GetAuditLogsAsync(
        int skip,
        int take,
        CancellationToken cancellationToken) =>
        await _dbContext.AuditLogs
            .AsNoTracking()
            .OrderByDescending(log => log.CreatedAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task AddAuditAsync(AuditLog auditLog, CancellationToken cancellationToken) =>
        await _dbContext.AuditLogs.AddAsync(auditLog, cancellationToken);

    public async Task AddOutboxAsync(OutboxEvent outboxEvent, CancellationToken cancellationToken) =>
        await _dbContext.OutboxEvents.AddAsync(outboxEvent, cancellationToken);

    public Task<int> PurgeExpiredAuditLogsAsync(CancellationToken cancellationToken) =>
        _dbContext.Database
            .SqlQuery<int>($"SELECT purge_expired_audit_logs() AS \"Value\"")
            .SingleAsync(cancellationToken);

    public async Task<DashboardSnapshot> GetDashboardAsync(
        IReadOnlyCollection<Guid>? branchIds,
        CancellationToken cancellationToken)
    {
        var customersQuery = _dbContext.Customers.AsQueryable();
        var assetsQuery = _dbContext.Assets.AsQueryable();
        var requestsQuery = _dbContext.ServiceRequests.AsQueryable();
        var ordersQuery = _dbContext.WorkOrders.AsQueryable();

        if (branchIds is not null)
        {
            var scopedBranchIds = branchIds.ToList();
            customersQuery = customersQuery.Where(customer => scopedBranchIds.Contains(customer.BranchId));
            assetsQuery = assetsQuery.Where(asset => scopedBranchIds.Contains(asset.Customer!.BranchId));
            requestsQuery = requestsQuery.Where(request => scopedBranchIds.Contains(request.BranchId));
            ordersQuery = ordersQuery.Where(order => scopedBranchIds.Contains(order.ServiceRequest!.BranchId));
        }

        var customers = await customersQuery.CountAsync(cancellationToken);
        var assets = await assetsQuery.CountAsync(cancellationToken);
        var openRequests = await requestsQuery.CountAsync(
            request => request.Status != ServiceRequestStatus.Closed &&
                       request.Status != ServiceRequestStatus.Rejected,
            cancellationToken);
        var activeOrders = await ordersQuery.CountAsync(
            order => order.Status != WorkOrderStatus.Delivered &&
                     order.Status != WorkOrderStatus.Cancelled &&
                     order.Status != WorkOrderStatus.Completed,
            cancellationToken);
        var completed = await ordersQuery.CountAsync(
            order => order.Status == WorkOrderStatus.Completed ||
                     order.Status == WorkOrderStatus.Delivered,
            cancellationToken);
        var totalCost = await ordersQuery
            .Where(order => order.Status == WorkOrderStatus.Completed ||
                            order.Status == WorkOrderStatus.Delivered)
            .SumAsync(order => order.LaborCost + order.PartsCost, cancellationToken);

        return new DashboardSnapshot(
            customers,
            assets,
            openRequests,
            activeOrders,
            completed,
            totalCost);
    }
}
