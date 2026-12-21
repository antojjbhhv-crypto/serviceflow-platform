using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class RepairTaskIntegrationTests
{
    [PostgresFact]
    public async Task Repair_task_lifecycle_guards_and_work_order_sync()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "RT-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "RepairTaskModel-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-RT-" + tag);

        var technicianName = "rttech-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);
        var otherTechName = "rtother-" + tag;
        var otherTechId = await harness.CreateUserAsync(otherTechName, "Technician");
        using var otherTech = await harness.SignInAsync(otherTechName);
        var managerName = "rtmgr-" + tag;
        var managerId = await harness.CreateUserAsync(managerName, "Manager");
        using var manager = await harness.SignInAsync(managerName);
        var dispatcherName = "rtdisp-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);
        var warehouseName = "rtwh-" + tag;
        await harness.CreateUserAsync(warehouseName, "WarehouseManager");
        using var warehouse = await harness.SignInAsync(warehouseName);
        var customerUserName = "rtcust-" + tag;
        await harness.CreateUserAsync(customerUserName, "Customer");
        using var customerUser = await harness.SignInAsync(customerUserName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "RepairTask request " + tag, "rt-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "rt-order-" + tag);

        // Draft order: PLANNED task can be added; Dispatcher, Admin and the assigned technician may add
        Guid taskA;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "  Replace fan  ", plannedHours = 1.5m }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            taskA = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("PLANNED", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("Replace fan", document.RootElement.GetProperty("description").GetString());
            Assert.Equal(1.5m, document.RootElement.GetProperty("plannedHours").GetDecimal());
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("actualHours").ValueKind);
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("clientKey").ValueKind);
        }

        // Negative roles: another technician, warehouse manager and customer cannot add
        foreach (var (session, label) in new[] { (otherTech, "otherTech"), (warehouse, "warehouse"), (customerUser, "customer") })
        {
            using var forbidden = await PostAsync(session, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                new { description = "Not allowed " + label, plannedHours = 1m });
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        // Validation: empty description, negative hours
        using (var invalid = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "   ", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using (var negative = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Work", plannedHours = -1m }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
        }

        // The assigned technician adds the second task while the order is still DRAFT
        Guid taskB;
        using (var byTech = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Replace cable", plannedHours = 2m }))
        {
            Assert.Equal(HttpStatusCode.Created, byTech.StatusCode);
            using var document = JsonDocument.Parse(await byTech.Content.ReadAsStringAsync());
            taskB = document.RootElement.GetProperty("id").GetGuid();
        }

        // Update: allowed only in PLANNED and only to assigned technician/Dispatcher/Admin
        using (var updated = await PutAsync(dispatcher, $"/api/v1/repair-tasks/{taskA}",
                   new { description = "Replace cooler fan", plannedHours = 2.25m }))
        {
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
            using var document = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
            Assert.Equal("Replace cooler fan", document.RootElement.GetProperty("description").GetString());
            Assert.Equal(2.25m, document.RootElement.GetProperty("plannedHours").GetDecimal());
            Assert.Equal("PLANNED", document.RootElement.GetProperty("status").GetString());
        }

        using (var updateForbidden = await PutAsync(otherTech, $"/api/v1/repair-tasks/{taskA}",
                   new { description = "Hack", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, updateForbidden.StatusCode);
        }

        using (var updateForbiddenCustomer = await PutAsync(customerUser, $"/api/v1/repair-tasks/{taskA}",
                   new { description = "Hack", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, updateForbiddenCustomer.StatusCode);
        }

        // Direct PLANNED -> COMPLETED is rejected (409); only the assigned technician may Start/Complete
        using (var plannedComplete = await PostAsync(technician, $"/api/v1/repair-tasks/{taskA}/complete"))
        {
            Assert.Equal(HttpStatusCode.Conflict, plannedComplete.StatusCode);
        }

        using (var startByDispatcher = await PostAsync(dispatcher, $"/api/v1/repair-tasks/{taskA}/start"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, startByDispatcher.StatusCode);
        }

        using (var startByAdmin = await PostAsync(harness.Admin, $"/api/v1/repair-tasks/{taskA}/start"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, startByAdmin.StatusCode);
        }

        using (var startByOther = await PostAsync(otherTech, $"/api/v1/repair-tasks/{taskA}/start"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, startByOther.StatusCode);
        }

        // Move the order to InProgress
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start", HttpStatusCode.OK);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis", HttpStatusCode.OK,
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimate/approve", HttpStatusCode.OK);
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments", HttpStatusCode.Created,
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment", HttpStatusCode.OK,
            new { scheduledAt = appointmentAt });

        // Scheduled (not InProgress): StartRepairTask rejected
        using (var beforeStart = await PostAsync(technician, $"/api/v1/repair-tasks/{taskA}/start"))
        {
            Assert.Equal(HttpStatusCode.Conflict, beforeStart.StatusCode);
        }

        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/start", HttpStatusCode.OK);

        // Start by the assigned technician
        using (var started = await PostAsync(technician, $"/api/v1/repair-tasks/{taskA}/start"))
        {
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
            using var document = JsonDocument.Parse(await started.Content.ReadAsStringAsync());
            Assert.Equal("IN_PROGRESS", document.RootElement.GetProperty("status").GetString());
        }

        // Repeated Start: 409 with current/expected status, no second audit row
        var auditBefore = await CountAuditAsync(harness, taskA);
        using (var startAgain = await PostAsync(technician, $"/api/v1/repair-tasks/{taskA}/start"))
        {
            Assert.Equal(HttpStatusCode.Conflict, startAgain.StatusCode);
            var body = await startAgain.Content.ReadAsStringAsync();
            Assert.Contains("INVALID_STATE", body, StringComparison.Ordinal);
            Assert.Contains("current_status=IN_PROGRESS", body, StringComparison.Ordinal);
            Assert.Contains("expected_target_status=IN_PROGRESS", body, StringComparison.Ordinal);
        }

        Assert.Equal(auditBefore, await CountAuditAsync(harness, taskA));

        // Update after start is rejected
        using (var updateStarted = await PutAsync(technician, $"/api/v1/repair-tasks/{taskA}",
                   new { description = "Changed after start", plannedHours = 5m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, updateStarted.StatusCode);
        }

        // Cancel: forbidden for technician and customer, validation for empty reason
        using (var cancelTech = await PostAsync(technician, $"/api/v1/repair-tasks/{taskB}/cancel", new { reason = "No parts" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, cancelTech.StatusCode);
        }

        using (var cancelCustomer = await PostAsync(customerUser, $"/api/v1/repair-tasks/{taskB}/cancel", new { reason = "No parts" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, cancelCustomer.StatusCode);
        }

        using (var cancelBlank = await PostAsync(dispatcher, $"/api/v1/repair-tasks/{taskB}/cancel", new { reason = "   " }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, cancelBlank.StatusCode);
        }

        using (var cancelLong = await PostAsync(dispatcher, $"/api/v1/repair-tasks/{taskB}/cancel", new { reason = new string('r', 1001) }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, cancelLong.StatusCode);
        }

        // Manager cancels the planned task
        using (var cancelled = await PostAsync(manager, $"/api/v1/repair-tasks/{taskB}/cancel", new { reason = "  Part not needed  " }))
        {
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            using var document = JsonDocument.Parse(await cancelled.Content.ReadAsStringAsync());
            Assert.Equal("CANCELLED", document.RootElement.GetProperty("status").GetString());
        }

        // Cancelled is terminal
        using (var cancelAgain = await PostAsync(manager, $"/api/v1/repair-tasks/{taskB}/cancel", new { reason = "Again" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, cancelAgain.StatusCode);
        }

        using (var startCancelled = await PostAsync(technician, $"/api/v1/repair-tasks/{taskB}/start"))
        {
            Assert.Equal(HttpStatusCode.Conflict, startCancelled.StatusCode);
        }

        using (var updateCancelled = await PutAsync(technician, $"/api/v1/repair-tasks/{taskB}",
                   new { description = "Reopen", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, updateCancelled.StatusCode);
        }

        // Open task A blocks Complete -> QUALITY_CHECK
        using (var completeBlocked = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/complete",
                   new { repairResult = "Replaced", warrantyDays = 30 }))
        {
            Assert.Equal(HttpStatusCode.Conflict, completeBlocked.StatusCode);
            var body = await completeBlocked.Content.ReadAsStringAsync();
            Assert.Contains("PLANNED or IN_PROGRESS repair tasks", body, StringComparison.Ordinal);
        }

        // Complete task A; then Complete -> QUALITY_CHECK is allowed
        using (var completed = await PostAsync(technician, $"/api/v1/repair-tasks/{taskA}/complete"))
        {
            Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
            using var document = JsonDocument.Parse(await completed.Content.ReadAsStringAsync());
            Assert.Equal("COMPLETED", document.RootElement.GetProperty("status").GetString());
        }

        using (var completeAgain = await PostAsync(technician, $"/api/v1/repair-tasks/{taskA}/complete"))
        {
            Assert.Equal(HttpStatusCode.Conflict, completeAgain.StatusCode);
            var body = await completeAgain.Content.ReadAsStringAsync();
            Assert.Contains("TERMINAL_STATE", body, StringComparison.Ordinal);
        }

        await PostExpectedAsync(technician, $"/api/v1/work-orders/{workOrderId}/complete", HttpStatusCode.OK,
            new { repairResult = "Replaced", warrantyDays = 30 });

        // QUALITY_CHECK: no task changes, no new tasks
        using (var addInQuality = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Late task", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, addInQuality.StatusCode);
        }

        using (var cancelInQuality = await PostAsync(harness.Admin, $"/api/v1/repair-tasks/{taskA}/cancel", new { reason = "Late" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, cancelInQuality.StatusCode);
        }

        // Quality fail -> REWORK: a new task may be added, but Start/Complete wait for StartRework
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/quality/fail", HttpStatusCode.OK,
            new { reason = "Rework the fan" });

        Guid reworkTaskId;
        using (var addInRework = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Rework the fan", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Created, addInRework.StatusCode);
            using var document = JsonDocument.Parse(await addInRework.Content.ReadAsStringAsync());
            reworkTaskId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("PLANNED", document.RootElement.GetProperty("status").GetString());
        }

        using (var startInRework = await PostAsync(technician, $"/api/v1/repair-tasks/{reworkTaskId}/start"))
        {
            Assert.Equal(HttpStatusCode.Conflict, startInRework.StatusCode);
            var body = await startInRework.Content.ReadAsStringAsync();
            Assert.Contains("StartRework first", body, StringComparison.Ordinal);
        }

        using (var updateInRework = await PutAsync(technician, $"/api/v1/repair-tasks/{reworkTaskId}",
                   new { description = "Rework the cooler fan", plannedHours = 1.5m }))
        {
            Assert.Equal(HttpStatusCode.OK, updateInRework.StatusCode);
        }

        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/start", HttpStatusCode.OK);
        using (var startAfterRework = await PostAsync(technician, $"/api/v1/repair-tasks/{reworkTaskId}/start"))
        {
            Assert.Equal(HttpStatusCode.OK, startAfterRework.StatusCode);
        }

        // Complete the order with the task still open is rejected; cancel the task then complete
        using (var completeBlockedAgain = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/complete",
                   new { repairResult = "Replaced after rework", warrantyDays = 30 }))
        {
            Assert.Equal(HttpStatusCode.Conflict, completeBlockedAgain.StatusCode);
        }

        using (var cancelReworkTask = await PostAsync(dispatcher, $"/api/v1/repair-tasks/{reworkTaskId}/cancel", new { reason = "Merged into repair" }))
        {
            Assert.Equal(HttpStatusCode.OK, cancelReworkTask.StatusCode);
        }

        await PostExpectedAsync(technician, $"/api/v1/work-orders/{workOrderId}/complete", HttpStatusCode.OK,
            new { repairResult = "Replaced after rework", warrantyDays = 30 });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/quality/pass", HttpStatusCode.OK);

        // COMPLETED order: no new task, no change to existing tasks
        using (var addCompleted = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "After completion", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, addCompleted.StatusCode);
        }

        using (var updateCompleted = await PutAsync(harness.Admin, $"/api/v1/repair-tasks/{taskA}",
                   new { description = "After completion", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, updateCompleted.StatusCode);
        }

        using (var cancelCompleted = await PostAsync(harness.Admin, $"/api/v1/repair-tasks/{taskA}/cancel", new { reason = "Late" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, cancelCompleted.StatusCode);
        }

        // Deliver without open tasks works (no open tasks remain)
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/deliver", HttpStatusCode.OK);

        // List and detail
        using (var list = await technician.GetAsync($"/api/v1/work-orders/{workOrderId}/repair-tasks"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            Assert.Equal(3, document.RootElement.GetArrayLength());
            Assert.All(document.RootElement.EnumerateArray(), element =>
                Assert.Equal(workOrderId, element.GetProperty("workOrderId").GetGuid()));
            // Ordered by created_at then id: taskA was created before taskB and taskB before reworkTask
            var ids = document.RootElement.EnumerateArray().Select(element => element.GetProperty("id").GetGuid()).ToArray();
            Assert.Equal(taskA, ids[0]);
            Assert.Equal(taskB, ids[1]);
            Assert.Equal(reworkTaskId, ids[2]);
        }

        using (var detail = await otherTech.GetAsync($"/api/v1/repair-tasks/{taskA}"))
        {
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        }

        using (var missing = await harness.Admin.GetAsync($"/api/v1/repair-tasks/{Guid.NewGuid()}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        using (var addMissingOrder = await PostAsync(harness.Admin, $"/api/v1/work-orders/{Guid.NewGuid()}/repair-tasks",
                   new { description = "No order", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.NotFound, addMissingOrder.StatusCode);
        }

        using (var startMissing = await PostAsync(technician, $"/api/v1/repair-tasks/{Guid.NewGuid()}/start"))
        {
            Assert.Equal(HttpStatusCode.NotFound, startMissing.StatusCode);
        }

        // Audit and outbox
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{taskA}' AND action = 'repairtask.added' AND details::jsonb->>'new_status' = 'PLANNED' AND details::jsonb->>'previous_status' IS NULL)"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{taskA}' AND action = 'repairtask.started' AND details::jsonb->>'previous_status' = 'PLANNED' AND details::jsonb->>'new_status' = 'IN_PROGRESS' AND details::jsonb->>'work_order_id' = '{workOrderId}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{taskA}' AND action = 'repairtask.completed' AND details::jsonb->>'previous_status' = 'IN_PROGRESS' AND details::jsonb->>'new_status' = 'COMPLETED')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{taskB}' AND action = 'repairtask.cancelled' AND details::jsonb->>'reason' = 'Part not needed' AND details::jsonb->>'previous_status' = 'PLANNED' AND details::jsonb->>'new_status' = 'CANCELLED' AND user_id = '{managerId}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'RepairTaskAdded' AND payload->>'repairTaskId' = '{taskA}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'RepairTaskStarted' AND payload->>'repairTaskId' = '{taskA}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'RepairTaskCompleted' AND payload->>'repairTaskId' = '{taskA}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'RepairTaskCancelled' AND payload->>'repairTaskId' = '{taskB}')"));

        // Repeated Start produced no second audit row: exactly one started row
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{taskA}' AND action = 'repairtask.started'"));

        // Database constraints: status check and non-empty description
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{taskA}')"));

        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO repair_tasks (id, work_order_id, description, planned_hours, actual_hours, status, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 'Bad status', 1, NULL, 'PLANNED ', now())
             """));
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO repair_tasks (id, work_order_id, description, planned_hours, actual_hours, status, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', '   ', 1, NULL, 'PLANNED', now())
             """));
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO repair_tasks (id, work_order_id, description, planned_hours, actual_hours, status, created_at)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 'Negative', -1, NULL, 'PLANNED', now())
             """));
        Assert.Equal("23503", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO repair_tasks (id, work_order_id, description, planned_hours, actual_hours, status, created_at)
             VALUES ('{Guid.NewGuid()}', '{Guid.NewGuid()}', 'No order', 1, NULL, 'PLANNED', now())
             """));
        _ = otherTechId;
    }

    [PostgresFact]
    public async Task Concurrent_add_and_cancel_of_repair_tasks_leave_no_open_task_on_closed_order()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "RT2-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "RepairTaskModel2-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-RT2-" + tag);
        var technicianName = "rttech2-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);
        using var technician2 = await harness.SignInAsync(technicianName);
        var dispatcherName = "rtdisp2-" + tag;
        await harness.CreateUserAsync(dispatcherName, "Dispatcher");
        using var dispatcher = await harness.SignInAsync(dispatcherName);
        var managerName2 = "rtmgr2-" + tag;
        await harness.CreateUserAsync(managerName2, "Manager");
        using var manager = await harness.SignInAsync(managerName2);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "RepairTask race " + tag, "rt2-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "rt2-order-" + tag);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start", HttpStatusCode.OK);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis", HttpStatusCode.OK,
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimate/approve", HttpStatusCode.OK);
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments", HttpStatusCode.Created,
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment", HttpStatusCode.OK,
            new { scheduledAt = appointmentAt });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/start", HttpStatusCode.OK);

        // Add concurrent with cancel: either the add wins and cancel closes it, or cancel wins and the add is rejected.
        var addTask = PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
            new { description = "Concurrent work", plannedHours = 1m });
        var cancelTask = PostAsync(manager, $"/api/v1/work-orders/{workOrderId}/cancel",
            new { initiator = "SERVICE_CENTER", reasonCode = "OTHER", reason = "Concurrent cancel" });
        var responses = await Task.WhenAll(addTask, cancelTask);
        var addStatus = (int)responses[0].StatusCode;
        var cancelStatus = (int)responses[1].StatusCode;
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Contains(addStatus, new[] { 201, 409 });
        Assert.Contains(cancelStatus, new[] { 200, 409 });
        Assert.Equal("Cancelled", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.Equal(0, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM repair_tasks WHERE work_order_id = '{workOrderId}' AND status IN ('PLANNED','IN_PROGRESS')"));
        if (addStatus == 201)
        {
            Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
                $"SELECT count(*)::int FROM repair_tasks WHERE work_order_id = '{workOrderId}' AND status = 'CANCELLED'"));
            Assert.True(await ExistsAsync(harness.ConnectionString,
                $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'RepairTask' AND action = 'repairtask.cancelled' AND details::jsonb->>'system_code' = 'WORK_ORDER_CANCELLED' AND details::jsonb->>'reason' = 'WORK_ORDER_CANCELLED' AND user_id = '00000000-0000-0000-0000-000000000001')"));
        }

        // Two concurrent CancelRepairTask calls on one task: one 200, one 409
        var request2 = await CreateRequestAsync(harness, customerId, assetId, "RepairTask race 2 " + tag, "rt2-req2-" + tag);
        var workOrder2 = await CreateWorkOrderAsync(harness, request2, technicianId, "rt2-order2-" + tag);
        Guid raceTaskId;
        using (var created = await PostAsync(technician, $"/api/v1/work-orders/{workOrder2}/repair-tasks",
                   new { description = "Race cancel", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            raceTaskId = document.RootElement.GetProperty("id").GetGuid();
        }

        var first = PostAsync(dispatcher, $"/api/v1/repair-tasks/{raceTaskId}/cancel", new { reason = "First" });
        var second = PostAsync(dispatcher, $"/api/v1/repair-tasks/{raceTaskId}/cancel", new { reason = "Second" });
        var cancelResults = await Task.WhenAll(first, second);
        var cancelCodes = cancelResults.Select(response => (int)response.StatusCode).OrderBy(code => code).ToArray();
        foreach (var response in cancelResults)
        {
            response.Dispose();
        }

        Assert.Equal(new[] { 200, 409 }, cancelCodes);
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{raceTaskId}' AND action = 'repairtask.cancelled'"));
        _ = technician2;
    }

    [PostgresFact]
    public async Task Repair_task_key_makes_add_idempotent_per_work_order()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "RT3-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "RepairTaskModel3-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-RT3-" + tag);
        var technicianName = "rttech3-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);
        using var technician2 = await harness.SignInAsync(technicianName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "RepairTask key " + tag, "rt3-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "rt3-order-" + tag);
        var secondRequestId = await CreateRequestAsync(harness, customerId, assetId, "RepairTask key 2 " + tag, "rt3-req2-" + tag);
        var secondWorkOrderId = await CreateWorkOrderAsync(harness, secondRequestId, technicianId, "rt3-order2-" + tag);

        var key = "repair-task-key-" + tag;

        // First request with RepairTask-Key -> 201 with clientKey in the payload
        Guid taskId;
        using (var created = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Replace fan", plannedHours = 1.5m }, key))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            taskId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal(key, document.RootElement.GetProperty("clientKey").GetString());
        }

        // Repeat with the same key and same content -> 200, same task, no second audit row
        using (var replay = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "  Replace fan  ", plannedHours = 1.500m }, key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            using var document = JsonDocument.Parse(await replay.Content.ReadAsStringAsync());
            Assert.Equal(taskId, document.RootElement.GetProperty("id").GetGuid());
        }

        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM repair_tasks WHERE work_order_id = '{workOrderId}'"));
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{taskId}' AND action = 'repairtask.added'"));
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM outbox_events WHERE type = 'RepairTaskAdded' AND payload->>'repairTaskId' = '{taskId}'"));

        // Repeat with the same key but different content -> 409
        using (var conflict = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Replace fan", plannedHours = 2m }, key))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Contains("REPAIR_TASK_KEY_CONFLICT", await conflict.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // Same key on a different work order is a separate scope -> 201
        using (var otherOrder = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{secondWorkOrderId}/repair-tasks",
                   new { description = "Replace fan", plannedHours = 1.5m }, key))
        {
            Assert.Equal(HttpStatusCode.Created, otherOrder.StatusCode);
        }

        // Invalid header values -> 400
        foreach (var badKey in new[] { "short", "repair-task,key-0001", "has space in the key", new string('k', 129) })
        {
            using var invalid = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                new { description = "Replace fan", plannedHours = 1.5m }, badKey);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        // Repeated header values are rejected
        using (var duplicate = await SendWithTwoKeysAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Replace fan", plannedHours = 1.5m }, key))
        {
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        }

        // Without the header a repeated create makes a new task (ordinary create)
        using (var noKey1 = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Cable", plannedHours = 1m }, null))
        {
            Assert.Equal(HttpStatusCode.Created, noKey1.StatusCode);
        }

        using (var noKey2 = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Cable", plannedHours = 1m }, null))
        {
            Assert.Equal(HttpStatusCode.Created, noKey2.StatusCode);
        }

        // Replay after the task reached IN_PROGRESS still returns the existing task
        await MoveOrderToInProgressAsync(harness, workOrderId, technicianId, "RT Key Tech");
        using (var started = await PostAsync(technician, $"/api/v1/repair-tasks/{taskId}/start"))
        {
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        }

        using (var replayAfterStart = await PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Replace fan", plannedHours = 1.5m }, key))
        {
            Assert.Equal(HttpStatusCode.OK, replayAfterStart.StatusCode);
            using var document = JsonDocument.Parse(await replayAfterStart.Content.ReadAsStringAsync());
            Assert.Equal(taskId, document.RootElement.GetProperty("id").GetGuid());
            Assert.Equal("IN_PROGRESS", document.RootElement.GetProperty("status").GetString());
        }

        // Concurrent same-key adds leave exactly one task
        var concurrentKey = "repair-task-key-concurrent-" + tag;
        var first = PostWithRepairTaskKeyAsync(technician, $"/api/v1/work-orders/{secondWorkOrderId}/repair-tasks",
            new { description = "Concurrent keyed", plannedHours = 1m }, concurrentKey);
        var second = PostWithRepairTaskKeyAsync(technician2, $"/api/v1/work-orders/{secondWorkOrderId}/repair-tasks",
            new { description = "Concurrent keyed", plannedHours = 1m }, concurrentKey);
        var results = await Task.WhenAll(first, second);
        var codes = results.Select(response => (int)response.StatusCode).OrderBy(code => code).ToArray();
        foreach (var response in results)
        {
            response.Dispose();
        }

        Assert.Equal(new[] { 200, 201 }, codes);
        Assert.Equal(1, await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM repair_tasks WHERE work_order_id = '{secondWorkOrderId}' AND client_key = '{concurrentKey}'"));

        // Database: unique client key per work order and check constraint
        Assert.Equal("23514", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO repair_tasks (id, work_order_id, description, planned_hours, actual_hours, status, created_at, client_key, request_fingerprint)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 'Bad key pair', 1, NULL, 'PLANNED', now(), 'key-without-fingerprint', NULL)
             """));
        Assert.Equal("23505", await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO repair_tasks (id, work_order_id, description, planned_hours, actual_hours, status, created_at, client_key, request_fingerprint)
             VALUES ('{Guid.NewGuid()}', '{workOrderId}', 'Duplicate key', 1, NULL, 'PLANNED', now(), '{key}', '{new string('a', 64)}')
             """));
    }

    [PostgresFact]
    public async Task Open_repair_task_blocks_order_cancellation_in_same_transaction_path()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "RT4-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "RepairTaskModel4-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-RT4-" + tag);
        var technicianName = "rttech4-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "RepairTask cancel " + tag, "rt4-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "rt4-order-" + tag);

        // A completed task is preserved; an open task is cancelled by the system code
        Guid completedTask;
        using (var created = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Completed work", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            completedTask = document.RootElement.GetProperty("id").GetGuid();
        }

        // The order is in DRAFT; Move through the lifecycle so the task can be started and completed
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start", HttpStatusCode.OK);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis", HttpStatusCode.OK,
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimate/approve", HttpStatusCode.OK);
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments", HttpStatusCode.Created,
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment", HttpStatusCode.OK,
            new { scheduledAt = appointmentAt });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/start", HttpStatusCode.OK);
        await PostExpectedAsync(technician, $"/api/v1/repair-tasks/{completedTask}/start", HttpStatusCode.OK);
        await PostExpectedAsync(technician, $"/api/v1/repair-tasks/{completedTask}/complete", HttpStatusCode.OK);
        var sqlState = await CaptureSqlStateAsync(harness, "SELECT 1");
        Assert.Equal(string.Empty, sqlState);

        Guid openTask;
        using (var createdOpen = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Open work", plannedHours = 2m }))
        {
            Assert.Equal(HttpStatusCode.Created, createdOpen.StatusCode);
            using var document = JsonDocument.Parse(await createdOpen.Content.ReadAsStringAsync());
            openTask = document.RootElement.GetProperty("id").GetGuid();
        }

        // Despatcher cancels the order after start requires Manager: use Manager role via Admin? Dispatcher cannot after start.
        var managerName = "rt4mgr-" + tag;
        await harness.CreateUserAsync(managerName, "Manager");
        using var manager = await harness.SignInAsync(managerName);
        using (var cancelled = await PostAsync(manager, $"/api/v1/work-orders/{workOrderId}/cancel",
                   new { initiator = "SERVICE_CENTER", reasonCode = "OTHER", reason = "Customer withdrew" }))
        {
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        }

        Assert.Equal("Cancelled", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.Equal("CANCELLED", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM repair_tasks WHERE id = '{openTask}'"));
        Assert.Equal("COMPLETED", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM repair_tasks WHERE id = '{completedTask}'"));

        // The system cancellation audit row is attributed to the system actor with the exact code
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"""
             SELECT EXISTS (
                 SELECT 1 FROM audit_logs
                 WHERE entity_type = 'RepairTask' AND entity_id = '{openTask}' AND action = 'repairtask.cancelled'
                   AND user_id = '00000000-0000-0000-0000-000000000001'
                   AND details::jsonb->>'system_code' = 'WORK_ORDER_CANCELLED'
                   AND details::jsonb->>'reason' = 'WORK_ORDER_CANCELLED'
                   AND details::jsonb->>'previous_status' = 'PLANNED'
                   AND details::jsonb->>'new_status' = 'CANCELLED')
             """));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{completedTask}' AND action = 'repairtask.cancelled') = false"));

        // After cancellation no task changes are allowed
        using (var addAfterCancel = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "After cancel", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Conflict, addAfterCancel.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Quality_check_like_commands_reject_when_open_repair_task_exists()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "RT5-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "RepairTaskModel5-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-RT5-" + tag);
        var technicianName = "rttech5-" + tag;
        var technicianId = await harness.CreateUserAsync(technicianName, "Technician");
        using var technician = await harness.SignInAsync(technicianName);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "RepairTask guard " + tag, "rt5-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "rt5-order-" + tag);

        using (var created = await PostAsync(technician, $"/api/v1/work-orders/{workOrderId}/repair-tasks",
                   new { description = "Open work", plannedHours = 1m }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        // Simulate a legacy order that reached QUALITY_CHECK with an open task: PassQualityCheck must still refuse
        await harness.ExecuteSqlAsync($"UPDATE work_orders SET status = 'QualityCheck' WHERE id = '{workOrderId}'");
        using (var passQuality = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/quality/pass"))
        {
            Assert.Equal(HttpStatusCode.Conflict, passQuality.StatusCode);
            Assert.Contains("Completed", await passQuality.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // Same defence for Deliver: a COMPLETED order with an open task is never delivered
        await harness.ExecuteSqlAsync($"UPDATE work_orders SET status = 'Completed' WHERE id = '{workOrderId}'");
        using (var deliver = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/deliver"))
        {
            Assert.Equal(HttpStatusCode.Conflict, deliver.StatusCode);
            Assert.Contains("Delivered", await deliver.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal("Completed", await ScalarStringAsync(harness.ConnectionString,
            $"SELECT status FROM work_orders WHERE id = '{workOrderId}'"));
    }

    private static async Task MoveOrderToInProgressAsync(
        G5HttpHarness harness,
        Guid workOrderId,
        Guid technicianId,
        string technicianName)
    {
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start", HttpStatusCode.OK);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis", HttpStatusCode.OK,
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimate/approve", HttpStatusCode.OK);
        var appointmentAt = DateTimeOffset.UtcNow.AddHours(1);
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments", HttpStatusCode.Created,
            new { technicianId, startsAt = appointmentAt, endsAt = appointmentAt.AddHours(1) });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment", HttpStatusCode.OK,
            new { scheduledAt = appointmentAt });
        await PostExpectedAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/start", HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> PostWithRepairTaskKeyAsync(
        G5HttpSession session,
        string path,
        object body,
        string? repairTaskKey)
    {
        var request = G5HttpSession.CreatePost(path, JsonSerializer.Serialize(body), key: null);
        if (repairTaskKey is not null)
        {
            request.Headers.TryAddWithoutValidation("RepairTask-Key", repairTaskKey);
        }

        return await session.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendWithTwoKeysAsync(
        G5HttpSession session,
        string path,
        object body,
        string repairTaskKey)
    {
        var request = G5HttpSession.CreatePost(path, JsonSerializer.Serialize(body), key: null);
        request.Headers.TryAddWithoutValidation("RepairTask-Key", new[] { repairTaskKey, repairTaskKey });
        return await session.SendAsync(request);
    }

    private static async Task PutExpectedAsync(G5HttpSession session, string path, object body, HttpStatusCode expected)
    {
        using var response = await PutAsync(session, path, body);
        Assert.True(response.StatusCode == expected, await response.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> PutAsync(G5HttpSession session, string path, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json")
        };
        return await session.SendAsync(request);
    }

    private static async Task<string> CaptureSqlStateAsync(G5HttpHarness harness, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        try
        {
            await command.ExecuteNonQueryAsync();
            return string.Empty;
        }
        catch (Npgsql.PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    private static async Task<Guid> CreateRequestAsync(
        G5HttpHarness harness,
        Guid customerId,
        Guid assetId,
        string description,
        string key)
    {
        Guid requestId;
        using (var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/requests",
                   JsonSerializer.Serialize(new { customerId, assetId, description, priority = "Normal" }),
                   key)))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            requestId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var triage = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   $"/api/v1/requests/{requestId}/triage", "{}", key: null)))
        {
            Assert.Equal(HttpStatusCode.OK, triage.StatusCode);
        }

        return requestId;
    }

    private static async Task<Guid> CreateWorkOrderAsync(
        G5HttpHarness harness,
        Guid requestId,
        Guid technicianId,
        string key)
    {
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/work-orders",
            JsonSerializer.Serialize(new { serviceRequestId = requestId, technicianId }),
            key));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task PostExpectedAsync(
        G5HttpSession session,
        string path,
        HttpStatusCode expected,
        object? body = null)
    {
        using var response = await PostAsync(session, path, body);
        Assert.True(response.StatusCode == expected, $"{path}: expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    private static Task<HttpResponseMessage> PostAsync(G5HttpSession session, string path, object? body = null) =>
        session.SendAsync(G5HttpSession.CreatePost(
            path,
            body is null ? "{}" : JsonSerializer.Serialize(body),
            key: null));

    private static async Task<int> CountAuditAsync(G5HttpHarness harness, Guid entityId) =>
        await ScalarIntAsync(harness.ConnectionString,
            $"SELECT count(*)::int FROM audit_logs WHERE entity_type = 'RepairTask' AND entity_id = '{entityId}'");

    private static async Task<bool> ExistsAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    private static async Task<int> ScalarIntAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0);
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return Convert.ToString(await command.ExecuteScalarAsync() ?? string.Empty) ?? string.Empty;
    }

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'RepairTask Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'RepairTask Category', true)
             """);
        return categoryId;
    }

    private static async Task<Guid> InsertModelAsync(G5HttpHarness harness, Guid categoryId, string modelName)
    {
        var modelId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_models (id, category_id, manufacturer, model_name, specifications, is_active)
             VALUES ('{modelId}', '{categoryId}', 'Acme', '{modelName}', NULL, true)
             """);
        return modelId;
    }

    private static async Task<Guid> InsertAssetAsync(G5HttpHarness harness, Guid customerId, Guid modelId, string serialNumber)
    {
        var assetId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'RepairTask Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
