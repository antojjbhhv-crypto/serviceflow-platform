using System.Net;
using System.Text.Json;
using Npgsql;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Operations;

public sealed class CustomerProfileIntegrationTests
{
    [PostgresFact]
    public async Task Customer_profile_supports_read_deactivate_reactivate_and_archive()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await CreateCustomerAsync(harness, tag);

        using (var anonymous = harness.CreateAnonymousClient())
        using (var response = await anonymous.GetAsync($"/api/v1/customers/{customerId}"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using (var response = await harness.Admin.GetAsync($"/api/v1/customers/{customerId}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Customer " + tag, document.RootElement.GetProperty("name").GetString());
            Assert.Equal("ACTIVE", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("Company", document.RootElement.GetProperty("kind").GetString());
            Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("archivedAt").ValueKind);
        }

        var updateBody = JsonSerializer.Serialize(new
        {
            name = "Updated " + tag,
            contactPerson = "Owner",
            phone = "+1",
            email = tag + "@test",
            address = "Updated address"
        });

        using (var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/customers/{customerId}"))
        {
            request.Content = JsonContent(updateBody);
            using var response = await harness.Admin.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/deactivate", ReasonBody("Contract ended")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("INACTIVE", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal("INACTIVE", await ScalarStringAsync(harness.ConnectionString, $"SELECT status FROM customers WHERE id = '{customerId}'"));
        Assert.Equal(
            "ACTIVE:INACTIVE",
            await ScalarStringAsync(
                harness.ConnectionString,
                "SELECT ((details::jsonb)->>'status_before') || ':' || ((details::jsonb)->>'status_after') FROM audit_logs WHERE action = 'customer.deactivated' ORDER BY created_at DESC LIMIT 1"));
        Assert.Equal(
            "INACTIVE",
            await ScalarStringAsync(
                harness.ConnectionString,
                "SELECT payload->>'status' FROM outbox_events WHERE type = 'CustomerDeactivated' ORDER BY occurred_at DESC LIMIT 1"));

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/reactivate", ReasonBody("Contract resumed")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("ACTIVE", document.RootElement.GetProperty("status").GetString());
        }

        Assert.Equal(
            "INACTIVE:ACTIVE",
            await ScalarStringAsync(
                harness.ConnectionString,
                "SELECT ((details::jsonb)->>'status_before') || ':' || ((details::jsonb)->>'status_after') FROM audit_logs WHERE action = 'customer.activated' ORDER BY created_at DESC LIMIT 1"));
        Assert.Equal(
            "ACTIVE",
            await ScalarStringAsync(
                harness.ConnectionString,
                "SELECT payload->>'status' FROM outbox_events WHERE type = 'CustomerReactivated' ORDER BY occurred_at DESC LIMIT 1"));

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/deactivate", ReasonBody("Closing account")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/archive", ReasonBody("Customer requested closure")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("INACTIVE", document.RootElement.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.String, document.RootElement.GetProperty("archivedAt").ValueKind);
            Assert.Equal(harness.AdminUserId, document.RootElement.GetProperty("archivedBy").GetGuid());
            Assert.Equal("Customer requested closure", document.RootElement.GetProperty("archiveReason").GetString());
        }

        using (var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/customers/{customerId}"))
        {
            request.Content = JsonContent(updateBody);
            using var response = await harness.Admin.SendAsync(request);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var archivedAuditDetails = await ScalarStringAsync(
            harness.ConnectionString,
            "SELECT details FROM audit_logs WHERE action = 'customer.archived' ORDER BY created_at DESC LIMIT 1");
        Assert.Contains("\"status_before\":\"INACTIVE\"", archivedAuditDetails);
        Assert.Contains("\"status_after\":\"INACTIVE\"", archivedAuditDetails);
        Assert.Contains("\"request_id\":", archivedAuditDetails);

        var outboxTypes = await ScalarStringAsync(
            harness.ConnectionString,
            "SELECT count(DISTINCT type)::text FROM outbox_events WHERE type IN ('CustomerUpdated', 'CustomerDeactivated', 'CustomerReactivated', 'CustomerArchived')");
        Assert.Equal("4", outboxTypes);
    }

    [PostgresFact]
    public async Task Customer_archive_requires_inactive_status_and_no_non_retired_assets()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await CreateCustomerAsync(harness, tag);

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/archive", ReasonBody("Too early")))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/deactivate", ReasonBody("Closing account")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var assetId = Guid.NewGuid();
        await ExecuteSqlAsync(
            harness.ConnectionString,
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'Profile Asset', 'Acme', 'M1', 'SN-{Guid.NewGuid():N}', NULL, NULL, 'HQ', '', 'ACTIVE', now())
             """);

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/archive", ReasonBody("Archiving")))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        await ExecuteSqlAsync(
            harness.ConnectionString,
            $"UPDATE assets SET status = 'RETIRED' WHERE id = '{assetId}'");

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/archive", ReasonBody("   ")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/archive", ReasonBody("Archiving")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Customer_contacts_support_list_primary_and_deactivate_commands()
    {
        await using var harness = await G5HttpHarness.CreateAsync(enableCustomerContactEndpoint: true);
        var tag = NewTag();
        var customerId = await CreateCustomerAsync(harness, tag);

        var firstContactId = await CreateContactAsync(harness, customerId, "First Contact", true, "contact1-" + tag);
        var secondContactId = await CreateContactAsync(harness, customerId, "Second Contact", true, "contact2-" + tag);

        using (var response = await harness.Admin.GetAsync($"/api/v1/customers/{customerId}/contacts"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var contacts = document.RootElement.EnumerateArray().ToList();
            Assert.Equal(2, contacts.Count);
            Assert.Single(contacts, item => item.GetProperty("isPrimary").GetBoolean());
            Assert.Equal(secondContactId, contacts.Single(item => item.GetProperty("isPrimary").GetBoolean()).GetProperty("id").GetGuid());
            Assert.All(contacts, item => Assert.Equal("ACTIVE", item.GetProperty("status").GetString()));
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/contacts/{firstContactId}/primary", "{}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.True(document.RootElement.GetProperty("isPrimary").GetBoolean());
        }

        Assert.Equal(
            firstContactId,
            await ScalarGuidAsync(harness.ConnectionString, $"SELECT id FROM customer_contacts WHERE customer_id = '{customerId}' AND is_primary = true"));

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/contacts/{firstContactId}/deactivate", "{}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("INACTIVE", document.RootElement.GetProperty("status").GetString());
            Assert.False(document.RootElement.GetProperty("isPrimary").GetBoolean());
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/contacts/{firstContactId}/primary", "{}"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{customerId}/contacts/{firstContactId}/deactivate", "{}"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var contactOutboxTypes = await ScalarStringAsync(
            harness.ConnectionString,
            "SELECT count(DISTINCT type)::text FROM outbox_events WHERE type IN ('CustomerPrimaryContactChanged', 'CustomerContactDeactivated')");
        Assert.Equal("2", contactOutboxTypes);
    }

    [PostgresFact]
    public async Task Customer_reason_length_is_limited_to_1000_characters()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var customerId = await CreateCustomerAsync(harness, NewTag());

        using (var response = await PostCommandAsync(
                   harness,
                   $"/api/v1/customers/{customerId}/deactivate",
                   ReasonBody(new string('a', 1001))))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using (var response = await PostCommandAsync(
                   harness,
                   $"/api/v1/customers/{customerId}/deactivate",
                   ReasonBody(new string('a', 1000))))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Service_requests_allow_out_of_service_and_reject_inactive_archived_customer_and_retired_asset()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();

        var activeCustomerId = await CreateCustomerAsync(harness, tag + "active");
        var activeAssetId = await InsertAssetAsync(harness, activeCustomerId, "ACTIVE");
        var outOfServiceAssetId = await InsertAssetAsync(harness, activeCustomerId, "OUT_OF_SERVICE");

        using (var response = await CreateServiceRequestAsync(harness, activeCustomerId, activeAssetId, tag + "ok"))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using (var response = await CreateServiceRequestAsync(harness, activeCustomerId, outOfServiceAssetId, tag + "oos"))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        var archivedAssetId = await InsertAssetAsync(harness, activeCustomerId, "ACTIVE");
        await ExecuteSqlAsync(
            harness.ConnectionString,
            $"UPDATE assets SET archived_at = now(), archived_by = '{harness.AdminUserId}', archive_reason = 'Asset archive' WHERE id = '{archivedAssetId}'");

        using (var response = await CreateServiceRequestAsync(harness, activeCustomerId, archivedAssetId, tag + "archived-asset"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{activeCustomerId}/deactivate", ReasonBody("Inactive")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await CreateServiceRequestAsync(harness, activeCustomerId, activeAssetId, tag + "inactive"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var archivedCustomerId = await CreateCustomerAsync(harness, tag + "archived");
        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{archivedCustomerId}/deactivate", ReasonBody("Archive")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{archivedCustomerId}/archive", ReasonBody("Archive")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var archivedCustomerAssetId = await InsertAssetAsync(harness, archivedCustomerId, "ACTIVE");
        using (var response = await CreateServiceRequestAsync(harness, archivedCustomerId, archivedCustomerAssetId, tag + "archived"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var retiredAssetCustomerId = await CreateCustomerAsync(harness, tag + "retired");
        var retiredAssetId = await InsertAssetAsync(harness, retiredAssetCustomerId, "RETIRED");
        using (var response = await CreateServiceRequestAsync(harness, retiredAssetCustomerId, retiredAssetId, tag + "retired"))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Asset_dtos_return_G15_uppercase_statuses_for_all_three_values()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var customerId = await CreateCustomerAsync(harness, NewTag());

        var expected = new Dictionary<Guid, string>();
        foreach (var status in new[] { "ACTIVE", "OUT_OF_SERVICE", "RETIRED" })
        {
            expected[await InsertAssetAsync(harness, customerId, status)] = status;
        }

        using var response = await harness.Admin.GetAsync($"/api/v1/assets?customerId={customerId}&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var assets = document.RootElement.EnumerateArray().ToList();
        Assert.Equal(3, assets.Count);
        Assert.All(assets, item =>
            Assert.Equal(expected[item.GetProperty("id").GetGuid()], item.GetProperty("status").GetString()));
    }

    [PostgresFact]
    public async Task Work_order_composite_requires_real_technician_and_respects_customer_asset_gates()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var technicianId = await InsertTechnicianAsync(harness, "Technician " + tag, harness.BranchId);

        var activeCustomerId = await CreateCustomerAsync(harness, tag + "active");
        var activeAssetId = await InsertAssetAsync(harness, activeCustomerId, "ACTIVE");
        var activeRequestId = await CreateTriagedRequestAsync(harness, activeCustomerId, activeAssetId, tag + "active");
        using (var response = await CreateWorkOrderAsync(harness, activeRequestId, tag + "active", technicianId))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Draft", document.RootElement.GetProperty("status").GetString());
            Assert.Equal(technicianId, document.RootElement.GetProperty("technicianId").GetGuid());
            Assert.Equal("Technician " + tag, document.RootElement.GetProperty("technicianName").GetString());
        }

        Assert.Equal(
            "Accepted",
            await ScalarStringAsync(harness.ConnectionString, $"SELECT status FROM service_requests WHERE id = '{activeRequestId}'"));

        using (var response = await CreateWorkOrderAsync(harness, activeRequestId, tag + "active-again", technicianId))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var archivedWorkAssetId = await InsertAssetAsync(harness, activeCustomerId, "ACTIVE");
        await ExecuteSqlAsync(
            harness.ConnectionString,
            $"UPDATE assets SET archived_at = now(), archived_by = '{harness.AdminUserId}', archive_reason = 'Asset archive' WHERE id = '{archivedWorkAssetId}'");
        var archivedAssetRequestId = await InsertTriagedRequestAsync(harness, activeCustomerId, archivedWorkAssetId);
        using (var response = await CreateWorkOrderAsync(harness, archivedAssetRequestId, tag + "archived-asset", technicianId))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var inactiveCustomerId = await CreateCustomerAsync(harness, tag + "inactive");
        var inactiveAssetId = await InsertAssetAsync(harness, inactiveCustomerId, "ACTIVE");
        var inactiveRequestId = await CreateTriagedRequestAsync(harness, inactiveCustomerId, inactiveAssetId, tag + "inactive");
        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{inactiveCustomerId}/deactivate", ReasonBody("Paused")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await CreateWorkOrderAsync(harness, inactiveRequestId, tag + "inactive", technicianId))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Draft", document.RootElement.GetProperty("status").GetString());
            Assert.Equal(technicianId, document.RootElement.GetProperty("technicianId").GetGuid());
        }

        Assert.Equal(
            "Accepted",
            await ScalarStringAsync(harness.ConnectionString, $"SELECT status FROM service_requests WHERE id = '{inactiveRequestId}'"));

        var archivedCustomerId = await CreateCustomerAsync(harness, tag + "archived");
        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{archivedCustomerId}/deactivate", ReasonBody("Archive")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/customers/{archivedCustomerId}/archive", ReasonBody("Archive")))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var archivedAssetId = await InsertAssetAsync(harness, archivedCustomerId, "ACTIVE");
        var archivedRequestId = await InsertTriagedRequestAsync(harness, archivedCustomerId, archivedAssetId);
        using (var response = await CreateWorkOrderAsync(harness, archivedRequestId, tag + "archived", technicianId))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        var retiredCustomerId = await CreateCustomerAsync(harness, tag + "retired");
        var retiredAssetId = await InsertAssetAsync(harness, retiredCustomerId, "RETIRED");
        var retiredRequestId = await InsertTriagedRequestAsync(harness, retiredCustomerId, retiredAssetId);
        using (var response = await CreateWorkOrderAsync(harness, retiredRequestId, tag + "retired", technicianId))
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        Assert.Equal("1", await ScalarStringAsync(harness.ConnectionString, $"SELECT count(*)::text FROM work_orders WHERE service_request_id = '{activeRequestId}'"));
        Assert.Equal("1", await ScalarStringAsync(harness.ConnectionString, $"SELECT count(*)::text FROM work_orders WHERE service_request_id = '{inactiveRequestId}'"));
        Assert.Equal("0", await ScalarStringAsync(harness.ConnectionString, $"SELECT count(*)::text FROM work_orders WHERE service_request_id = '{archivedAssetRequestId}'"));
        Assert.Equal("0", await ScalarStringAsync(harness.ConnectionString, $"SELECT count(*)::text FROM work_orders WHERE service_request_id = '{archivedRequestId}'"));
        Assert.Equal("0", await ScalarStringAsync(harness.ConnectionString, $"SELECT count(*)::text FROM work_orders WHERE service_request_id = '{retiredRequestId}'"));
    }

    [PostgresFact]
    public async Task Work_order_composite_rejects_unknown_inactive_wrong_role_or_other_branch_technician()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var tag = NewTag();
        var customerId = await CreateCustomerAsync(harness, tag + "tech");
        var assetId = await InsertAssetAsync(harness, customerId, "ACTIVE");

        var otherBranchId = await InsertBranchAsync(harness, tag);
        var unknownId = Guid.NewGuid();
        var noRoleId = await InsertTechnicianAsync(harness, "No Role " + tag, harness.BranchId, grantRole: false);
        var inactiveId = await InsertTechnicianAsync(harness, "Inactive " + tag, harness.BranchId, status: "INACTIVE");
        var otherBranchTechnicianId = await InsertTechnicianAsync(harness, "Other Branch " + tag, otherBranchId);
        var grantedAccessTechnicianId = await InsertTechnicianAsync(
            harness,
            "Granted " + tag,
            otherBranchId,
            grantBranchAccess: true,
            accessBranchId: harness.BranchId);

        foreach (var candidateId in new[] { unknownId, noRoleId, inactiveId, otherBranchTechnicianId })
        {
            var suffix = candidateId.ToString("N")[..8];
            var requestId = await CreateTriagedRequestAsync(harness, customerId, assetId, tag + suffix);
            using var response = await CreateWorkOrderAsync(harness, requestId, tag + suffix, candidateId);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(
                "0",
                await ScalarStringAsync(harness.ConnectionString, $"SELECT count(*)::text FROM work_orders WHERE service_request_id = '{requestId}'"));
            Assert.Equal(
                "Triaged",
                await ScalarStringAsync(harness.ConnectionString, $"SELECT status FROM service_requests WHERE id = '{requestId}'"));
        }

        var grantedRequestId = await CreateTriagedRequestAsync(harness, customerId, assetId, tag + "granted");
        using (var response = await CreateWorkOrderAsync(harness, grantedRequestId, tag + "granted", grantedAccessTechnicianId))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using (var response = await harness.Admin.GetAsync($"/api/v1/technicians?branchId={harness.BranchId}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var ids = document.RootElement.EnumerateArray()
                .Select(item => item.GetProperty("id").GetGuid())
                .ToList();
            Assert.Contains(grantedAccessTechnicianId, ids);
            Assert.DoesNotContain(otherBranchTechnicianId, ids);
            Assert.DoesNotContain(inactiveId, ids);
            Assert.DoesNotContain(noRoleId, ids);
        }
    }

    private static async Task<Guid> InsertAssetAsync(G5HttpHarness harness, Guid customerId, string status)
    {
        var assetId = Guid.NewGuid();
        await ExecuteSqlAsync(
            harness.ConnectionString,
            $"""
             INSERT INTO assets (id, customer_id, equipment_model_id, name, manufacturer, model_name, serial_number, purchased_on, warranty_until, location, specifications, status, created_at)
             VALUES ('{assetId}', '{customerId}', NULL, 'Request Asset', 'Acme', 'M1', 'SN-{Guid.NewGuid():N}', NULL, NULL, 'HQ', '', '{status}', now())
             """);
        return assetId;
    }

    private static Task<HttpResponseMessage> CreateServiceRequestAsync(
        G5HttpHarness harness,
        Guid customerId,
        Guid assetId,
        string key)
    {
        var body = JsonSerializer.Serialize(new
        {
            customerId,
            assetId,
            description = "Service request test",
            priority = "Normal"
        });
        return harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/requests", body, "profile-request-" + key));
    }

    private static async Task<Guid> CreateTriagedRequestAsync(
        G5HttpHarness harness,
        Guid customerId,
        Guid assetId,
        string key)
    {
        Guid requestId;
        using (var response = await CreateServiceRequestAsync(harness, customerId, assetId, key))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            requestId = document.RootElement.GetProperty("id").GetGuid();
        }

        using (var response = await PostCommandAsync(harness, $"/api/v1/requests/{requestId}/triage", "{}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        return requestId;
    }

    private static async Task<Guid> InsertTriagedRequestAsync(
        G5HttpHarness harness,
        Guid customerId,
        Guid assetId)
    {
        var requestId = Guid.NewGuid();
        var number = "REQ-RAW-" + requestId.ToString("N")[..12].ToUpperInvariant();
        await ExecuteSqlAsync(
            harness.ConnectionString,
            $"""
             INSERT INTO service_requests (id, number, customer_id, asset_id, branch_id, description, priority, status, created_by_user_id, dispatcher_id, created_at, updated_at, closed_at)
             VALUES ('{requestId}', '{number}', '{customerId}', '{assetId}', '{harness.BranchId}', 'Raw triaged request', 'Normal', 'Triaged', '{harness.AdminUserId}', NULL, now(), now(), NULL)
             """);
        return requestId;
    }

    private static Task<HttpResponseMessage> CreateWorkOrderAsync(
        G5HttpHarness harness,
        Guid serviceRequestId,
        string key,
        Guid technicianId)
    {
        var body = JsonSerializer.Serialize(new { serviceRequestId, technicianId });
        return harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/work-orders", body, "profile-wo-" + key));
    }

    private static async Task<Guid> InsertBranchAsync(G5HttpHarness harness, string tag)
    {
        var branchId = Guid.NewGuid();
        await ExecuteSqlAsync(
            harness.ConnectionString,
            $"""
             INSERT INTO branches (id, code, name, display_timezone, is_active, created_at)
             VALUES ('{branchId}', 'BR-{tag}', 'Branch {tag}', 'UTC', true, now())
             """);
        return branchId;
    }

    private static async Task<Guid> InsertTechnicianAsync(
        G5HttpHarness harness,
        string displayName,
        Guid? primaryBranchId,
        string status = "ACTIVE",
        bool grantRole = true,
        bool grantBranchAccess = false,
        Guid? accessBranchId = null)
    {
        var userId = Guid.NewGuid();
        var unique = userId.ToString("N");
        await using var connection = new NpgsqlConnection(harness.ConnectionString);
        await connection.OpenAsync();

        await using (var user = new NpgsqlCommand(
            """
            INSERT INTO users (id, branch_id, email, normalized_email, user_name, normalized_user_name,
                               email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled,
                               access_failed_count, full_name, status, created_at, updated_at)
            VALUES (@id, @branch_id, @email, @normalized_email, @user_name, @normalized_user_name,
                    false, false, false, true, 0, @full_name, @status, now(), now())
            """,
            connection))
        {
            user.Parameters.AddWithValue("id", userId);
            user.Parameters.AddWithValue("branch_id", (object?)primaryBranchId ?? DBNull.Value);
            user.Parameters.AddWithValue("email", $"tech-{unique}@test");
            user.Parameters.AddWithValue("normalized_email", $"TECH-{unique}@TEST");
            user.Parameters.AddWithValue("user_name", $"tech-{unique}");
            user.Parameters.AddWithValue("normalized_user_name", $"TECH-{unique}");
            user.Parameters.AddWithValue("full_name", displayName);
            user.Parameters.AddWithValue("status", status);
            await user.ExecuteNonQueryAsync();
        }

        if (grantRole)
        {
            var roleId = await GetOrCreateTechnicianRoleAsync(connection);
            await using var userRole = new NpgsqlCommand(
                "INSERT INTO user_roles (user_id, role_id) VALUES (@user_id, @role_id)",
                connection);
            userRole.Parameters.AddWithValue("user_id", userId);
            userRole.Parameters.AddWithValue("role_id", roleId);
            await userRole.ExecuteNonQueryAsync();
        }

        if (grantBranchAccess && accessBranchId is not null)
        {
            await using var access = new NpgsqlCommand(
                "INSERT INTO user_branch_access (user_id, branch_id, access_scope, granted_at) VALUES (@user_id, @branch_id, NULL, now())",
                connection);
            access.Parameters.AddWithValue("user_id", userId);
            access.Parameters.AddWithValue("branch_id", accessBranchId.Value);
            await access.ExecuteNonQueryAsync();
        }

        return userId;
    }

    private static async Task<Guid> GetOrCreateTechnicianRoleAsync(NpgsqlConnection connection)
    {
        await using (var select = new NpgsqlCommand(
                         "SELECT id FROM roles WHERE code = 'TECHNICIAN' LIMIT 1",
                         connection))
        {
            if (await select.ExecuteScalarAsync() is Guid existing)
            {
                return existing;
            }
        }

        var roleId = Guid.NewGuid();
        await using var insert = new NpgsqlCommand(
            "INSERT INTO roles (id, code, name, normalized_name, concurrency_stamp) " +
            "VALUES (@id, 'TECHNICIAN', 'Technician', 'TECHNICIAN', @stamp)",
            connection);
        insert.Parameters.AddWithValue("id", roleId);
        insert.Parameters.AddWithValue("stamp", Guid.NewGuid().ToString());
        await insert.ExecuteNonQueryAsync();
        return roleId;
    }

    private static string NewTag() => Guid.NewGuid().ToString("N")[..10];

    private static string CustomerBody(string tag) =>
        JsonSerializer.Serialize(new
        {
            name = "Customer " + tag,
            contactPerson = "Owner",
            phone = "+1",
            email = tag + "@test",
            address = "Test address"
        });

    private static string ContactBody(string fullName, bool isPrimary)
    {
        return JsonSerializer.Serialize(new
        {
            fullName,
            email = "contact@test",
            phone = "+1",
            position = "Head",
            isPrimary
        });
    }

    private static string ReasonBody(string reason) => JsonSerializer.Serialize(new { reason });

    private static ByteArrayContent JsonContent(string json)
    {
        var content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(json));
        content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        return content;
    }

    private static async Task<Guid> CreateCustomerAsync(G5HttpHarness harness, string tag)
    {
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            "/api/v1/customers",
            CustomerBody(tag),
            "profile-customer-" + tag));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("ACTIVE", document.RootElement.GetProperty("status").GetString());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateContactAsync(
        G5HttpHarness harness,
        Guid customerId,
        string fullName,
        bool isPrimary,
        string key)
    {
        using var response = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
            $"/api/v1/customers/{customerId}/contacts",
            ContactBody(fullName, isPrimary),
            key));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<HttpResponseMessage> PostCommandAsync(
        G5HttpHarness harness,
        string path,
        string body) =>
        await harness.Admin.SendAsync(G5HttpSession.CreatePost(path, body, key: null));

    private static async Task ExecuteSqlAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync() ?? string.Empty);
    }

    private static async Task<Guid> ScalarGuidAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (Guid)(await command.ExecuteScalarAsync() ?? Guid.Empty);
    }
}
