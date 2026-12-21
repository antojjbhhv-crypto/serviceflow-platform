using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class AppointmentSchedulingIntegrationTests
{
    [PostgresFact]
    public async Task Appointment_lifecycle_reschedule_cancel_and_overlap_guards()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "AP-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "ApptModel-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-AP-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Appointment request " + tag, "ap-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "ap-order-" + tag);
        var secondRequestId = await CreateRequestAsync(harness, customerId, assetId, "Appointment request 2 " + tag, "ap-req2-" + tag);
        var secondWorkOrderId = await CreateWorkOrderAsync(harness, secondRequestId, technicianId, "ap-order2-" + tag);

        var day = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

        // Wrong technician: appointment must belong to the assigned technician
        using (var wrongTechnician = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId = Guid.NewGuid(), startsAt = day, endsAt = day.AddHours(1) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, wrongTechnician.StatusCode);
        }

        // XA-07: ends_at must be after starts_at
        using (var badInterval = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId, startsAt = day, endsAt = day }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, badInterval.StatusCode);
        }

        Guid firstId;
        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId, startsAt = day, endsAt = day.AddHours(1), note = "Morning visit" }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
            firstId = document.RootElement.GetProperty("id").GetGuid();
            Assert.Equal("Planned", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("Morning visit", document.RootElement.GetProperty("note").GetString());
        }

        // XA-08 application pre-check: overlapping active appointment of the same technician
        using (var overlap = await PostAsync(harness.Admin, $"/api/v1/work-orders/{secondWorkOrderId}/appointments",
                   new { technicianId, startsAt = day.AddMinutes(30), endsAt = day.AddHours(2) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, overlap.StatusCode);
        }

        // G8: a 30-minute buffer is required between appointments of one technician.
        using (var tooClose = await PostAsync(harness.Admin, $"/api/v1/work-orders/{secondWorkOrderId}/appointments",
                   new { technicianId, startsAt = day.AddHours(1), endsAt = day.AddHours(2) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, tooClose.StatusCode);
        }

        using (var afterBuffer = await PostAsync(harness.Admin, $"/api/v1/work-orders/{secondWorkOrderId}/appointments",
                   new { technicianId, startsAt = day.AddHours(1).AddMinutes(30), endsAt = day.AddHours(2).AddMinutes(30) }))
        {
            Assert.Equal(HttpStatusCode.Created, afterBuffer.StatusCode);
        }

        // XA-08 database exclusion constraint: direct insert inside the same slot fails
        var sqlState = await CaptureSqlStateAsync(harness,
            $"""
             INSERT INTO appointments (id, work_order_id, technician_id, starts_at, ends_at, status, note)
             VALUES ('{Guid.NewGuid()}', '{secondWorkOrderId}', '{technicianId}', '{day.AddMinutes(15):O}', '{day.AddMinutes(45):O}', 'Planned', '')
             """);
        Assert.Equal("23P01", sqlState);

        // A cancelled appointment does not block the slot
        using (var cancelled = await PostAsync(harness.Admin, $"/api/v1/appointments/{firstId}/cancel"))
        {
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
            using var document = JsonDocument.Parse(await cancelled.Content.ReadAsStringAsync());
            Assert.Equal("Cancelled", document.RootElement.GetProperty("status").GetString());
        }

        // Cancelled is terminal
        using (var cancelAgain = await PostAsync(harness.Admin, $"/api/v1/appointments/{firstId}/cancel"))
        {
            Assert.Equal(HttpStatusCode.Conflict, cancelAgain.StatusCode);
        }

        using (var rescheduleCancelled = await PutAsync(harness.Admin, $"/api/v1/appointments/{firstId}",
                   new { startsAt = day.AddHours(3), endsAt = day.AddHours(4) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, rescheduleCancelled.StatusCode);
        }

        // Slot is free again after cancellation
        using (var reused = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId, startsAt = day.AddMinutes(15), endsAt = day.AddMinutes(45), note = "Reused slot" }))
        {
            Assert.Equal(HttpStatusCode.Created, reused.StatusCode);
        }

        // Reschedule into an occupied slot is rejected
        Guid thirdId;
        using (var third = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId, startsAt = day.AddHours(5), endsAt = day.AddHours(6) }))
        {
            Assert.Equal(HttpStatusCode.Created, third.StatusCode);
            using var document = JsonDocument.Parse(await third.Content.ReadAsStringAsync());
            thirdId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var rescheduleOverlap = await PutAsync(harness.Admin, $"/api/v1/appointments/{thirdId}",
                   new { startsAt = day.AddMinutes(20), endsAt = day.AddMinutes(40) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, rescheduleOverlap.StatusCode);
        }

        using (var reschedule = await PutAsync(harness.Admin, $"/api/v1/appointments/{thirdId}",
                   new { startsAt = day.AddHours(6), endsAt = day.AddHours(7), note = "Moved" }))
        {
            Assert.Equal(HttpStatusCode.OK, reschedule.StatusCode);
            using var document = JsonDocument.Parse(await reschedule.Content.ReadAsStringAsync());
            Assert.Equal("Moved", document.RootElement.GetProperty("note").GetString());
            Assert.Equal(day.AddHours(6), document.RootElement.GetProperty("startsAt").GetDateTimeOffset());
        }

        // List and audit/outbox
        using (var list = await harness.Admin.GetAsync($"/api/v1/appointments?workOrderId={workOrderId}"))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using var document = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            Assert.True(document.RootElement.GetArrayLength() >= 3);
        }

        using (var detail = await harness.Admin.GetAsync($"/api/v1/appointments/{thirdId}"))
        {
            Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        }

        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'AppointmentCreated' AND payload->>'workOrderId' = '{workOrderId}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'AppointmentCancelled' AND payload->>'appointmentId' = '{firstId}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM outbox_events WHERE type = 'AppointmentRescheduled' AND payload->>'appointmentId' = '{thirdId}')"));
        Assert.True(await ExistsAsync(harness.ConnectionString,
            $"SELECT EXISTS (SELECT 1 FROM audit_logs WHERE entity_type = 'Appointment' AND entity_id = '{thirdId}')"));

        // Delivered / cancelled work order cannot receive appointments
        await harness.ExecuteSqlAsync($"UPDATE work_orders SET status = 'Delivered' WHERE id = '{workOrderId}'");
        using (var afterDelivery = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId, startsAt = day.AddDays(2), endsAt = day.AddDays(2).AddHours(1) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, afterDelivery.StatusCode);
        }
    }

    [PostgresFact]
    public async Task ScheduleWork_requires_an_active_appointment_for_the_assigned_technician()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "AP3-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "ApptModel3-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-AP3-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Schedule request " + tag, "ap3-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "ap3-order-" + tag);
        await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis/start");
        await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/diagnosis",
            new { diagnosis = "Fault", laborCost = 0m, partsCost = 0m });
        await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/estimate/approve");

        var day = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

        // No appointment yet: baseline ScheduleWork precondition is not met
        using (var noAppointment = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment",
                   new { scheduledAt = day.AddMinutes(15) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, noAppointment.StatusCode);
        }

        // Legacy /schedule must not bypass the appointment, buffer and branch checks.
        using (var legacyNoAppointment = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule",
                   new { technicianId, technicianName = "Legacy Tech", scheduledAt = day.AddMinutes(15) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, legacyNoAppointment.StatusCode);
        }

        using (var created = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/appointments",
                   new { technicianId, startsAt = day, endsAt = day.AddHours(1) }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        // A moment outside the appointment interval does not satisfy ScheduleWork
        using (var outside = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment",
                   new { scheduledAt = day.AddHours(2) }))
        {
            Assert.Equal(HttpStatusCode.Conflict, outside.StatusCode);
        }

        using (var scheduled = await PostAsync(harness.Admin, $"/api/v1/work-orders/{workOrderId}/schedule/appointment",
                   new { scheduledAt = day.AddMinutes(15) }))
        {
            Assert.Equal(HttpStatusCode.OK, scheduled.StatusCode);
            using var document = JsonDocument.Parse(await scheduled.Content.ReadAsStringAsync());
            Assert.Equal("Scheduled", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal("Scheduled", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT status FROM work_orders WHERE id = '{workOrderId}'"));
        Assert.Equal("Accepted", await ScalarStringAsync(
            harness.ConnectionString, $"SELECT status FROM service_requests WHERE id = '{requestId}'"));
    }

    [PostgresFact]
    public async Task Concurrent_overlapping_appointments_for_one_technician_leave_one_winner()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "AP2-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "ApptModel2-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-AP2-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Race request " + tag, "ap2-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "ap2-order-" + tag);
        var day = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

        using var sessionA = await harness.SignInAsync(G5HttpHarness.AdminUserName);
        using var sessionB = await harness.SignInAsync(G5HttpHarness.AdminUserName);
        var responses = await Task.WhenAll(
            sessionA.SendAsync(G5HttpSession.CreatePost(
                $"/api/v1/work-orders/{workOrderId}/appointments",
                JsonSerializer.Serialize(new { technicianId, startsAt = day, endsAt = day.AddHours(1) }),
                key: null)),
            sessionB.SendAsync(G5HttpSession.CreatePost(
                $"/api/v1/work-orders/{workOrderId}/appointments",
                JsonSerializer.Serialize(new { technicianId, startsAt = day.AddMinutes(30), endsAt = day.AddHours(2) }),
                key: null)));
        var codes = responses.Select(response => (int)response.StatusCode).OrderBy(code => code).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal(new[] { 201, 409 }, codes);
        Assert.Equal(1, await ScalarIntAsync(
            harness.ConnectionString,
            $"SELECT count(*)::int FROM appointments WHERE technician_id = '{technicianId}' AND status <> 'Cancelled'"));
    }

    [PostgresFact]
    public async Task Concurrent_buffer_only_appointments_for_one_technician_leave_one_winner()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await SeedCustomerAsync(harness, tag);
        var categoryId = await InsertCategoryAsync(harness, "AP4-CAT-" + tag);
        var modelId = await InsertModelAsync(harness, categoryId, "ApptModel4-" + tag);
        var assetId = await InsertAssetAsync(harness, customerId, modelId, "SN-AP4-" + tag);
        var technicianId = await SeedTechnicianAsync(harness, tag);

        var requestId = await CreateRequestAsync(harness, customerId, assetId, "Buffer race request " + tag, "ap4-req-" + tag);
        var workOrderId = await CreateWorkOrderAsync(harness, requestId, technicianId, "ap4-order-" + tag);
        var secondRequestId = await CreateRequestAsync(harness, customerId, assetId, "Buffer race request 2 " + tag, "ap4-req2-" + tag);
        var secondWorkOrderId = await CreateWorkOrderAsync(harness, secondRequestId, technicianId, "ap4-order2-" + tag);

        var day = new DateTimeOffset(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
        using var sessionA = await harness.SignInAsync(G5HttpHarness.AdminUserName);
        using var sessionB = await harness.SignInAsync(G5HttpHarness.AdminUserName);
        var responses = await Task.WhenAll(
            sessionA.SendAsync(G5HttpSession.CreatePost(
                $"/api/v1/work-orders/{workOrderId}/appointments",
                JsonSerializer.Serialize(new { technicianId, startsAt = day, endsAt = day.AddHours(1) }),
                key: null)),
            sessionB.SendAsync(G5HttpSession.CreatePost(
                $"/api/v1/work-orders/{secondWorkOrderId}/appointments",
                JsonSerializer.Serialize(new { technicianId, startsAt = day.AddMinutes(75), endsAt = day.AddHours(2).AddMinutes(15) }),
                key: null)));

        // 09:00-10:00 and 10:15-11:15 do not overlap, but the 15-minute gap is below
        // the 30-minute G8 buffer. The technician-row lock must serialize both checks.
        var codes = responses.Select(response => (int)response.StatusCode).OrderBy(code => code).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal(new[] { 201, 409 }, codes);
        Assert.Equal(1, await ScalarIntAsync(
            harness.ConnectionString,
            $"SELECT count(*)::int FROM appointments WHERE technician_id = '{technicianId}' AND status <> 'Cancelled'"));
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

    private static async Task PostAsync(G5HttpHarness harness, string path, object? body = null)
    {
        using var response = await PostAsync(harness.Admin, path, body);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }

    private static Task<HttpResponseMessage> PostAsync(G5HttpSession session, string path, object? body = null) =>
        session.SendAsync(G5HttpSession.CreatePost(
            path,
            body is null ? "{}" : JsonSerializer.Serialize(body),
            key: null));

    private static Task<HttpResponseMessage> PutAsync(G5HttpSession session, string path, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json")
        };
        return session.SendAsync(request);
    }

    private static async Task<bool> ExistsAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    private static async Task<Guid> SeedCustomerAsync(G5HttpHarness harness, string tag)
    {
        var customerId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO customers (id, branch_id, name, contact_person, phone, email, address, kind, status, created_at, updated_at)
             VALUES ('{customerId}', '{harness.BranchId}', 'Appt Customer {tag}', 'Owner', '+1', '{customerId:N}@test', 'Address', 'company', 'ACTIVE', now(), now())
             """);
        return customerId;
    }

    private static async Task<Guid> InsertCategoryAsync(G5HttpHarness harness, string code)
    {
        var categoryId = Guid.NewGuid();
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO equipment_categories (id, parent_id, code, name, is_active)
             VALUES ('{categoryId}', NULL, '{code}', 'Appt Category', true)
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
             VALUES ('{assetId}', '{customerId}', '{modelId}', 'Appt Asset', 'Acme', 'Model', '{serialNumber}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);
        return assetId;
    }

    private static async Task<Guid> SeedTechnicianAsync(G5HttpHarness harness, string tag)
    {
        var technicianId = Guid.NewGuid();
        var roleId = await ScalarGuidAsync(harness.ConnectionString, "SELECT id FROM roles WHERE code = 'TECHNICIAN' LIMIT 1");
        if (roleId == Guid.Empty)
        {
            roleId = Guid.NewGuid();
            await harness.ExecuteSqlAsync(
                $"""
                 INSERT INTO roles (id, code, name, normalized_name, concurrency_stamp)
                 VALUES ('{roleId}', 'TECHNICIAN', 'Technician', 'TECHNICIAN', '{Guid.NewGuid()}')
                 """);
        }

        var unique = technicianId.ToString("N");
        await harness.ExecuteSqlAsync(
            $"""
             INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                                email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                                access_failed_count, full_name, status, created_at, updated_at)
             VALUES ('{technicianId}', '{harness.BranchId}', 'aptech-{unique}@test', 'APTECH-{unique}@TEST',
                     'aptech-{unique}', 'APTECH-{unique}', false, false, false, true, 0, 'Appt Tech {tag}', 'ACTIVE', now(), now());

             INSERT INTO user_roles (user_id, role_id) VALUES ('{technicianId}', '{roleId}');

             INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at)
             VALUES ('{technicianId}', '{harness.BranchId}', NULL, now());
             """);
        return technicianId;
    }

    private static async Task<int> ScalarIntAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0);
    }

    private static async Task<Guid> ScalarGuidAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync() is Guid value ? value : Guid.Empty;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];
}
