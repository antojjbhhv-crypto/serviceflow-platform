using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Domain.Equipment;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Identity;

namespace ServiceFlow.Infrastructure.Persistence.Configurations.Operations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    private const string NameNotEmptyCheck =
        @"btrim(name, E'\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000') <> ''";

    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", table =>
        {
            table.HasCheckConstraint("ck_customers_kind", "kind IN ('person','company')");
            table.HasCheckConstraint("ck_customers_status", "status IN ('ACTIVE','INACTIVE')");
            table.HasCheckConstraint("ck_customers_name_not_empty", NameNotEmptyCheck);
        });

        builder.HasKey(customer => customer.Id);
        builder.Property(customer => customer.Id).HasColumnName("id");
        builder.Property(customer => customer.BranchId).HasColumnName("branch_id").IsRequired();
        builder.Property(customer => customer.Kind)
            .HasColumnName("kind")
            .HasConversion(
                kind => ToDatabaseKind(kind),
                value => FromDatabaseKind(value))
            .HasDefaultValue(CustomerKind.Company)
            .IsRequired();
        builder.Property(customer => customer.Name).HasColumnName("name").IsRequired();
        builder.Property(customer => customer.ContactPerson).HasColumnName("contact_person");
        builder.Property(customer => customer.Phone).HasColumnName("phone");
        builder.Property(customer => customer.Email).HasColumnName("email");
        builder.Property(customer => customer.Address).HasColumnName("address");
        builder.Property(customer => customer.Status)
            .HasColumnName("status")
            .HasConversion(
                status => ToDatabaseStatus(status),
                value => FromDatabaseStatus(value))
            .IsRequired();
        builder.Property(customer => customer.ArchivedAt).HasColumnName("archived_at");
        builder.Property(customer => customer.ArchivedBy).HasColumnName("archived_by");
        builder.Property(customer => customer.ArchiveReason).HasColumnName("archive_reason");
        builder.Property(customer => customer.AnonymizedAt).HasColumnName("anonymized_at");
        builder.Property(customer => customer.AnonymizedBy).HasColumnName("anonymized_by");
        builder.Property(customer => customer.CreatedAt).HasColumnName("created_at");
        builder.Property(customer => customer.UpdatedAt).HasColumnName("updated_at");
        builder.HasIndex(customer => customer.Name);
        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(customer => customer.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(customer => customer.ArchivedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(customer => customer.AnonymizedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static string ToDatabaseKind(CustomerKind kind) => kind switch
    {
        CustomerKind.Person => "person",
        CustomerKind.Company => "company",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown customer kind.")
    };

    private static CustomerKind FromDatabaseKind(string value) => value switch
    {
        "person" => CustomerKind.Person,
        "company" => CustomerKind.Company,
        _ => throw new InvalidOperationException($"Unknown customer kind '{value}'.")
    };

    private static string ToDatabaseStatus(CustomerStatus status) => status switch
    {
        CustomerStatus.Active => "ACTIVE",
        CustomerStatus.Inactive => "INACTIVE",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown customer status.")
    };

    private static CustomerStatus FromDatabaseStatus(string value) => value switch
    {
        "ACTIVE" => CustomerStatus.Active,
        "INACTIVE" => CustomerStatus.Inactive,
        _ => throw new InvalidOperationException($"Unknown customer status '{value}'.")
    };
}

public sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("assets", table =>
        {
            table.HasCheckConstraint("ck_assets_status", "status IN ('ACTIVE','OUT_OF_SERVICE','RETIRED')");
        });
        builder.HasKey(asset => asset.Id);
        builder.Property(asset => asset.Id).HasColumnName("id");
        builder.Property(asset => asset.CustomerId).HasColumnName("customer_id").IsRequired();
        builder.Property(asset => asset.EquipmentModelId).HasColumnName("equipment_model_id");
        builder.Property(asset => asset.Name).HasColumnName("name").IsRequired();
        builder.Property(asset => asset.Manufacturer).HasColumnName("manufacturer");
        builder.Property(asset => asset.ModelName).HasColumnName("model_name");
        builder.Property(asset => asset.SerialNumber).HasColumnName("serial_number").IsRequired();
        builder.Property(asset => asset.InventoryNumber).HasColumnName("inventory_number");
        builder.Property(asset => asset.PurchasedOn).HasColumnName("purchased_on");
        builder.Property(asset => asset.WarrantyUntil).HasColumnName("warranty_until");
        builder.Property(asset => asset.Location).HasColumnName("location");
        builder.Property(asset => asset.Specifications).HasColumnName("specifications");
        builder.Property(asset => asset.Status)
            .HasColumnName("status")
            .HasConversion(
                status => ToDatabaseStatus(status),
                value => FromDatabaseStatus(value))
            .IsRequired();
        builder.Property(asset => asset.ArchivedAt).HasColumnName("archived_at");
        builder.Property(asset => asset.ArchivedBy).HasColumnName("archived_by");
        builder.Property(asset => asset.ArchiveReason).HasColumnName("archive_reason");
        builder.Property(asset => asset.CreatedAt).HasColumnName("created_at");
        builder.HasAlternateKey(asset => new { asset.CustomerId, asset.Id });
        builder.HasIndex(asset => asset.CustomerId);
        builder.HasIndex(asset => asset.EquipmentModelId);
        builder.HasIndex(asset => asset.ArchivedBy);
        builder.HasIndex(asset => asset.SerialNumber).IsUnique();
        builder.HasIndex(asset => asset.InventoryNumber)
            .IsUnique()
            .HasDatabaseName("ux_assets_inventory_number");
        builder.HasOne(asset => asset.Customer)
            .WithMany()
            .HasForeignKey(asset => asset.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EquipmentModel>()
            .WithMany()
            .HasForeignKey(asset => asset.EquipmentModelId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(asset => asset.ArchivedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static string ToDatabaseStatus(AssetStatus status) => status switch
    {
        AssetStatus.Active => "ACTIVE",
        AssetStatus.OutOfService => "OUT_OF_SERVICE",
        AssetStatus.Retired => "RETIRED",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown asset status.")
    };

    private static AssetStatus FromDatabaseStatus(string value) => value switch
    {
        "ACTIVE" => AssetStatus.Active,
        "OUT_OF_SERVICE" => AssetStatus.OutOfService,
        "RETIRED" => AssetStatus.Retired,
        _ => throw new InvalidOperationException($"Unknown asset status '{value}'.")
    };
}

public sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> builder)
    {
        builder.ToTable("service_requests");
        builder.HasKey(request => request.Id);
        builder.Property(request => request.Id).HasColumnName("id");
        builder.Property(request => request.Number).HasColumnName("number").IsRequired();
        builder.Property(request => request.CustomerId).HasColumnName("customer_id").IsRequired();
        builder.Property(request => request.AssetId).HasColumnName("asset_id").IsRequired();
        builder.Property(request => request.BranchId).HasColumnName("branch_id").IsRequired();
        builder.Property(request => request.Description).HasColumnName("description").IsRequired();
        builder.Property(request => request.Priority).HasColumnName("priority").HasConversion<string>().IsRequired();
        builder.Property(request => request.Status).HasColumnName("status").HasConversion<string>().IsRequired();
        builder.Property(request => request.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(request => request.CustomerContactId).HasColumnName("customer_contact_id");
        builder.Property(request => request.DispatcherId).HasColumnName("dispatcher_id");
        builder.Property(request => request.CreatedAt).HasColumnName("created_at");
        builder.Property(request => request.UpdatedAt).HasColumnName("updated_at");
        builder.Property(request => request.ClosedAt).HasColumnName("closed_at");
        builder.Property(request => request.ClosedReason).HasColumnName("closed_reason").IsRequired();
        builder.Property(request => request.ReopenedReason).HasColumnName("reopened_reason").IsRequired();
        builder.HasIndex(request => request.Number).IsUnique();
        builder.HasIndex(request => request.Status);
        builder.HasIndex(request => request.CustomerContactId);
        builder.HasOne(request => request.Customer)
            .WithMany()
            .HasForeignKey(request => request.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerContact>()
            .WithMany()
            .HasForeignKey(request => new { request.CustomerId, request.CustomerContactId })
            .HasPrincipalKey(contact => new { contact.CustomerId, contact.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(request => request.Asset)
            .WithMany()
            .HasForeignKey(request => new { request.CustomerId, request.AssetId })
            .HasPrincipalKey(asset => new { asset.CustomerId, asset.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> builder)
    {
        builder.ToTable("work_orders", table =>
        {
            table.HasCheckConstraint(
                "ck_work_orders_rework_reason",
                "status <> 'Rework' OR btrim(rework_reason) <> ''");
            table.HasCheckConstraint(
            "ck_work_orders_cancellation_metadata",
            "((status = 'Cancelled' AND cancel_initiator IN ('SERVICE_CENTER','CUSTOMER','SYSTEM') AND cancel_reason_code IN ('DUPLICATE','NOT_REPAIRABLE','CUSTOMER_DECLINED','PARTS_UNAVAILABLE','OTHER') AND cancel_reason IS NOT NULL AND btrim(cancel_reason) <> '' AND cancelled_by IS NOT NULL AND cancelled_at IS NOT NULL) OR (status <> 'Cancelled' AND cancel_initiator IS NULL AND cancel_reason_code IS NULL AND cancel_reason IS NULL AND cancelled_by IS NULL AND cancelled_at IS NULL))");
        });
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).HasColumnName("id");
        builder.Property(order => order.Number).HasColumnName("number").IsRequired();
        builder.Property(order => order.ServiceRequestId).HasColumnName("service_request_id").IsRequired();
        builder.Property(order => order.TechnicianId).HasColumnName("technician_id");
        builder.Property(order => order.TechnicianName).HasColumnName("technician_name");
        builder.Property(order => order.Status).HasColumnName("status").HasConversion<string>().IsRequired();
        builder.Property(order => order.ScheduledAt).HasColumnName("scheduled_at");
        builder.Property(order => order.StartedAt).HasColumnName("started_at");
        builder.Property(order => order.CompletedAt).HasColumnName("completed_at");
        builder.Property(order => order.Diagnosis).HasColumnName("diagnosis");
        builder.Property(order => order.RepairResult).HasColumnName("repair_result");
        builder.Property(order => order.ReworkReason).HasColumnName("rework_reason").IsRequired().HasDefaultValue("");
        builder.Property(order => order.WarrantyDays).HasColumnName("warranty_days");
        builder.Property(order => order.LaborCost).HasColumnName("labor_cost").HasPrecision(12, 2);
        builder.Property(order => order.PartsCost).HasColumnName("parts_cost").HasPrecision(12, 2);
        builder.Property(order => order.EstimateDecision)
            .HasColumnName("estimate_decision")
            .HasConversion<string>()
            .IsRequired();
        builder.Property(order => order.CancelReason).HasColumnName("cancel_reason");
        builder.Property(order => order.CancelInitiator).HasColumnName("cancel_initiator").HasMaxLength(32);
        builder.Property(order => order.CancelReasonCode).HasColumnName("cancel_reason_code").HasMaxLength(32);
        builder.Property(order => order.CancelledBy).HasColumnName("cancelled_by");
        builder.Property(order => order.CancelledAt).HasColumnName("cancelled_at");
        builder.Property(order => order.CreatedAt).HasColumnName("created_at");
        builder.Property(order => order.UpdatedAt).HasColumnName("updated_at");
        builder.HasIndex(order => order.Number).IsUnique();
        builder.HasOne(order => order.ServiceRequest)
            .WithMany()
            .HasForeignKey(order => order.ServiceRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(order => order.CancelledBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PartConfiguration : IEntityTypeConfiguration<Part>
{
    public void Configure(EntityTypeBuilder<Part> builder)
    {
        builder.ToTable("parts");
        builder.HasKey(part => part.Id);
        builder.Property(part => part.Id).HasColumnName("id");
        builder.Property(part => part.Sku).HasColumnName("sku").IsRequired();
        builder.Property(part => part.Name).HasColumnName("name").IsRequired();
        builder.Property(part => part.Unit).HasColumnName("unit").IsRequired();
        builder.Property(part => part.UnitPrice).HasColumnName("unit_price").HasPrecision(12, 2);
        builder.Property(part => part.IsActive).HasColumnName("is_active");
        builder.HasIndex(part => part.Sku).IsUnique();
    }
}

public sealed class PartReservationConfiguration : IEntityTypeConfiguration<PartReservation>
{
    public void Configure(EntityTypeBuilder<PartReservation> builder)
    {
        builder.ToTable("part_reservations");
        builder.HasKey(reservation => reservation.Id);
        builder.Property(reservation => reservation.Id).HasColumnName("id");
        builder.Property(reservation => reservation.WorkOrderId).HasColumnName("work_order_id").IsRequired();
        builder.Property(reservation => reservation.PartId).HasColumnName("part_id").IsRequired();
        builder.Property(reservation => reservation.Quantity).HasColumnName("quantity");
        builder.Property(reservation => reservation.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .IsRequired();
        builder.Property(reservation => reservation.ExternalReservationId)
            .HasColumnName("external_reservation_id");
        builder.Property(reservation => reservation.FailureReason).HasColumnName("failure_reason");
        builder.Property(reservation => reservation.CreatedAt).HasColumnName("created_at");
        builder.Property(reservation => reservation.UpdatedAt).HasColumnName("updated_at");
        builder.HasOne(reservation => reservation.Part)
            .WithMany()
            .HasForeignKey(reservation => reservation.PartId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(reservation => reservation.WorkOrder)
            .WithMany()
            .HasForeignKey(reservation => reservation.WorkOrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(reservation => new { reservation.WorkOrderId, reservation.PartId })
            .IsUnique()
            .HasFilter("status IN ('Pending', 'Reserved', 'PendingRelease')")
            .HasDatabaseName("ux_part_reservations_active");
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");
        builder.HasKey(log => log.Id);
        builder.Property(log => log.Id).HasColumnName("id");
        builder.Property(log => log.UserId).HasColumnName("user_id");
        builder.Property(log => log.Action).HasColumnName("action").IsRequired();
        builder.Property(log => log.EntityType).HasColumnName("entity_type").IsRequired();
        builder.Property(log => log.EntityId).HasColumnName("entity_id");
        builder.Property(log => log.Details).HasColumnName("details");
        builder.Property(log => log.RequestId).HasColumnName("request_id").HasMaxLength(128).IsRequired().HasDefaultValue("");
        builder.Property(log => log.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(log => log.CreatedAt);
    }
}

public sealed class OutboxEventConfiguration : IEntityTypeConfiguration<OutboxEvent>
{
    public void Configure(EntityTypeBuilder<OutboxEvent> builder)
    {
        builder.ToTable("outbox_events");
        builder.HasKey(outbox => outbox.Id);
        builder.Property(outbox => outbox.Id).HasColumnName("id");
        builder.Property(outbox => outbox.Type).HasColumnName("type").IsRequired();
        builder.Property(outbox => outbox.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        builder.Property(outbox => outbox.OccurredAt).HasColumnName("occurred_at");
        builder.Property(outbox => outbox.PublishedAt).HasColumnName("published_at");
        builder.HasIndex(outbox => outbox.PublishedAt);
    }
}

public sealed class EstimateConfiguration : IEntityTypeConfiguration<Estimate>
{
    public void Configure(EntityTypeBuilder<Estimate> builder)
    {
        builder.ToTable("estimates", table =>
        {
            table.HasCheckConstraint(
                "ck_estimates_status",
                "status IN ('Draft','PendingApproval','Approved','Rejected')");
            table.HasCheckConstraint(
                "ck_estimates_version_positive",
                "version >= 1");
            table.HasCheckConstraint(
                "ck_estimates_currency_allowed",
                "currency IN ('RUB','USD','EUR','CNY','KZT','BYN','UAH','TRY','GBP')");
            table.HasCheckConstraint(
                "ck_estimates_totals_non_negative",
                "labor_total >= 0 AND parts_total >= 0 AND extra_total >= 0 AND total >= 0 AND total = labor_total + parts_total + extra_total");
            table.HasCheckConstraint(
                "ck_estimates_tax_rate_range",
                "tax_rate >= 0 AND tax_rate <= 100");
            table.HasCheckConstraint(
                "ck_estimates_tax_consistency",
                "tax_rate >= 0 AND tax_amount >= 0 AND total_with_tax >= 0 AND tax_amount = round(total * tax_rate / 100, 2) AND total_with_tax = total + tax_amount");
            table.HasCheckConstraint(
                "ck_estimates_approval_metadata",
                "(status = 'Approved' AND approved_by IS NOT NULL AND approved_at IS NOT NULL AND rejection_reason = '') OR (status <> 'Approved' AND approved_by IS NULL AND approved_at IS NULL)");
            table.HasCheckConstraint(
                "ck_estimates_rejection_metadata",
                "(status = 'Rejected' AND btrim(rejection_reason) <> '') OR (status <> 'Rejected' AND rejection_reason = '')");
        });
        builder.HasKey(estimate => estimate.Id);
        builder.Property(estimate => estimate.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(estimate => estimate.WorkOrderId).HasColumnName("work_order_id").IsRequired();
        builder.Property(estimate => estimate.Version).HasColumnName("version").IsRequired();
        builder.Property(estimate => estimate.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(estimate => estimate.LaborTotal).HasColumnName("labor_total").HasPrecision(18, 2);
        builder.Property(estimate => estimate.PartsTotal).HasColumnName("parts_total").HasColumnType("numeric(18,2)");
        builder.Property(estimate => estimate.ExtraTotal).HasColumnName("extra_total").HasPrecision(18, 2);
        builder.Property(estimate => estimate.Total).HasColumnName("total").HasPrecision(18, 2);
        builder.Property(estimate => estimate.Currency)
            .HasColumnName("currency")
            .HasColumnType("char(3)")
            .HasMaxLength(3)
            .IsFixedLength()
            .IsRequired();
        builder.Property(estimate => estimate.TaxRate).HasColumnName("tax_rate").HasPrecision(5, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(estimate => estimate.TaxAmount).HasColumnName("tax_amount").HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(estimate => estimate.TotalWithTax).HasColumnName("total_with_tax").HasPrecision(18, 2).HasDefaultValue(0m).IsRequired();
        builder.Property(estimate => estimate.ApprovedBy).HasColumnName("approved_by");
        builder.Property(estimate => estimate.ApprovedAt).HasColumnName("approved_at");
        builder.Property(estimate => estimate.RejectionReason).HasColumnName("rejection_reason").IsRequired();
        builder.Property(estimate => estimate.ValidUntil).HasColumnName("valid_until");
        builder.Property(estimate => estimate.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(estimate => new { estimate.WorkOrderId, estimate.Version })
            .IsUnique()
            .HasDatabaseName("ux_estimates_work_order_version");
        builder.HasIndex(estimate => estimate.WorkOrderId)
            .IsUnique()
            .HasFilter("status = 'Approved'")
            .HasDatabaseName("ux_estimates_approved_per_work_order");
        builder.HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(estimate => estimate.WorkOrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(estimate => estimate.ApprovedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(estimate => estimate.Items);
    }
}

public sealed class EstimateItemConfiguration : IEntityTypeConfiguration<EstimateItem>
{
    public void Configure(EntityTypeBuilder<EstimateItem> builder)
    {
        builder.ToTable("estimate_items", table =>
        {
            table.HasCheckConstraint(
                "ck_estimate_items_kind",
                "kind IN ('Labor','Part','Extra')");
            table.HasCheckConstraint(
                "ck_estimate_items_quantity_positive",
                "quantity > 0");
            table.HasCheckConstraint(
                "ck_estimate_items_unit_price_non_negative",
                "unit_price >= 0 AND line_total >= 0");
            table.HasCheckConstraint(
                "ck_estimate_items_part_reference",
                "(kind = 'Part' AND part_id IS NOT NULL) OR (kind <> 'Part' AND part_id IS NULL)");
        });
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(item => item.EstimateId).HasColumnName("estimate_id").IsRequired();
        builder.Property(item => item.Kind)
            .HasColumnName("kind")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(item => item.Description).HasColumnName("description").IsRequired();
        builder.Property(item => item.PartId).HasColumnName("part_id");
        builder.Property(item => item.Quantity).HasColumnName("quantity").HasColumnType("numeric(18,4)");
        builder.Property(item => item.UnitPrice).HasColumnName("unit_price").HasPrecision(18, 2);
        builder.Property(item => item.LineTotal).HasColumnName("line_total").HasPrecision(18, 2);
        builder.HasIndex(item => item.EstimateId).HasDatabaseName("ix_estimate_items_estimate_id");
        builder.HasIndex(item => item.PartId).HasDatabaseName("ix_estimate_items_part_id");
        builder.HasOne<Part>()
            .WithMany()
            .HasForeignKey(item => item.PartId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Estimate>()
            .WithMany()
            .HasForeignKey(item => item.EstimateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DiagnosticConfiguration : IEntityTypeConfiguration<Diagnostic>
{
    public void Configure(EntityTypeBuilder<Diagnostic> builder)
    {
        builder.ToTable("diagnostics", table =>
        {
            table.HasCheckConstraint(
                "ck_diagnostics_final_content",
                "(is_final = false) OR (btrim(fault_category) <> '' AND btrim(conclusion) <> '')");
            table.HasCheckConstraint(
                "ck_diagnostics_estimated_hours_non_negative",
                "estimated_hours IS NULL OR estimated_hours >= 0");
        });
        builder.HasKey(diagnostic => diagnostic.Id);
        builder.Property(diagnostic => diagnostic.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(diagnostic => diagnostic.WorkOrderId).HasColumnName("work_order_id").IsRequired();
        builder.Property(diagnostic => diagnostic.AuthorId).HasColumnName("author_id").IsRequired();
        builder.Property(diagnostic => diagnostic.FaultCategory).HasColumnName("fault_category").IsRequired();
        builder.Property(diagnostic => diagnostic.Conclusion).HasColumnName("conclusion").IsRequired();
        builder.Property(diagnostic => diagnostic.Complexity).HasColumnName("complexity").IsRequired();
        builder.Property(diagnostic => diagnostic.EstimatedHours).HasColumnName("estimated_hours").HasPrecision(10, 2);
        builder.Property(diagnostic => diagnostic.IsFinal).HasColumnName("is_final").IsRequired();
        builder.Property(diagnostic => diagnostic.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(diagnostic => diagnostic.WorkOrderId)
            .HasDatabaseName("ix_diagnostics_work_order_id");
        builder.HasIndex(diagnostic => diagnostic.AuthorId)
            .HasDatabaseName("ix_diagnostics_author_id");
        builder.HasIndex(diagnostic => diagnostic.WorkOrderId)
            .IsUnique()
            .HasFilter("is_final = true")
            .HasDatabaseName("ux_diagnostics_final_per_work_order");
        builder.HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(diagnostic => diagnostic.WorkOrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(diagnostic => diagnostic.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("appointments", table =>
        {
            table.HasCheckConstraint(
                "ck_appointments_interval",
                "ends_at > starts_at");
            table.HasCheckConstraint(
                "ck_appointments_status",
                "status IN ('Planned','Confirmed','Cancelled')");
        });
        builder.HasKey(appointment => appointment.Id);
        builder.Property(appointment => appointment.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(appointment => appointment.WorkOrderId).HasColumnName("work_order_id").IsRequired();
        builder.Property(appointment => appointment.TechnicianId).HasColumnName("technician_id").IsRequired();
        builder.Property(appointment => appointment.StartsAt).HasColumnName("starts_at");
        builder.Property(appointment => appointment.EndsAt).HasColumnName("ends_at");
        builder.Property(appointment => appointment.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(appointment => appointment.Note).HasColumnName("note").IsRequired();
        builder.HasIndex(appointment => appointment.WorkOrderId)
            .HasDatabaseName("ix_appointments_work_order_id");
        builder.HasIndex(appointment => appointment.TechnicianId)
            .HasDatabaseName("ix_appointments_technician_id");
        builder.HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(appointment => appointment.WorkOrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(appointment => appointment.TechnicianId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications");
        builder.HasKey(notification => notification.Id);
        builder.Property(notification => notification.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(notification => notification.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(notification => notification.Type).HasColumnName("type").HasMaxLength(100).IsRequired();
        builder.Property(notification => notification.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
        builder.Property(notification => notification.Body).HasColumnName("body").HasMaxLength(1000).IsRequired();
        builder.Property(notification => notification.EntityType).HasColumnName("entity_type").HasMaxLength(100).IsRequired();
        builder.Property(notification => notification.EntityId).HasColumnName("entity_id").IsRequired();
        builder.Property(notification => notification.ReadAt).HasColumnName("read_at");
        builder.Property(notification => notification.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(notification => new { notification.UserId, notification.CreatedAt })
            .HasDatabaseName("ix_notifications_user_id_created_at");
        builder.HasIndex(notification => new { notification.EntityType, notification.EntityId })
            .HasDatabaseName("ix_notifications_entity");
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(notification => notification.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class WorkLogConfiguration : IEntityTypeConfiguration<WorkLog>
{
    public void Configure(EntityTypeBuilder<WorkLog> builder)
    {
        builder.ToTable("work_logs", table =>
        {
            table.HasCheckConstraint(
                "ck_work_logs_state",
                "(ended_at IS NULL AND minutes IS NULL) OR (ended_at >= started_at AND minutes = floor(extract(epoch FROM (ended_at - started_at)) / 60))");
            table.HasCheckConstraint(
                "ck_work_logs_minutes_non_negative",
                "minutes IS NULL OR minutes >= 0");
        });
        builder.HasKey(workLog => workLog.Id);
        builder.Property(workLog => workLog.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(workLog => workLog.WorkOrderId).HasColumnName("work_order_id").IsRequired();
        builder.Property(workLog => workLog.TechnicianId).HasColumnName("technician_id").IsRequired();
        builder.Property(workLog => workLog.StartedAt).HasColumnName("started_at").IsRequired();
        builder.Property(workLog => workLog.EndedAt).HasColumnName("ended_at");
        builder.Property(workLog => workLog.Minutes).HasColumnName("minutes");
        builder.Property(workLog => workLog.Comment).HasColumnName("comment").IsRequired();
        builder.HasIndex(workLog => workLog.WorkOrderId)
            .HasDatabaseName("ix_work_logs_work_order_id");
        builder.HasIndex(workLog => workLog.TechnicianId)
            .HasDatabaseName("ix_work_logs_technician_id");
        builder.HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(workLog => workLog.WorkOrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(workLog => workLog.TechnicianId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class RepairTaskConfiguration : IEntityTypeConfiguration<RepairTask>
{
    private const string DescriptionNotEmptyCheck =
        @"btrim(description, E'\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000') <> ''";

    public void Configure(EntityTypeBuilder<RepairTask> builder)
    {
        builder.ToTable("repair_tasks", table =>
        {
            table.HasCheckConstraint(
                "ck_repair_tasks_status",
                "status IN ('PLANNED','IN_PROGRESS','COMPLETED','CANCELLED')");
            table.HasCheckConstraint(
                "ck_repair_tasks_planned_hours",
                "planned_hours >= 0");
            table.HasCheckConstraint(
                "ck_repair_tasks_actual_hours",
                "actual_hours IS NULL OR actual_hours >= 0");
            table.HasCheckConstraint(
                "ck_repair_tasks_description_not_empty",
                DescriptionNotEmptyCheck);
            table.HasCheckConstraint(
                "ck_repair_tasks_client_key",
                "(client_key IS NULL AND request_fingerprint IS NULL) OR (client_key IS NOT NULL AND request_fingerprint IS NOT NULL AND char_length(client_key) BETWEEN 1 AND 128 AND char_length(request_fingerprint) = 64)");
        });
        builder.HasKey(task => task.Id);
        builder.Property(task => task.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(task => task.WorkOrderId).HasColumnName("work_order_id").IsRequired();
        builder.Property(task => task.Description).HasColumnName("description").IsRequired();
        builder.Property(task => task.PlannedHours).HasColumnName("planned_hours").HasPrecision(10, 2);
        builder.Property(task => task.ActualHours).HasColumnName("actual_hours").HasPrecision(10, 2);
        builder.Property(task => task.Status)
            .HasColumnName("status")
            .HasConversion(
                status => ToDatabaseStatus(status),
                value => FromDatabaseStatus(value))
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(task => task.CreatedAt).HasColumnName("created_at");
        builder.Property(task => task.ClientKey).HasColumnName("client_key").HasMaxLength(128);
        builder.Property(task => task.RequestFingerprint).HasColumnName("request_fingerprint").HasMaxLength(64);
        builder.HasIndex(task => task.WorkOrderId)
            .HasDatabaseName("ix_repair_tasks_work_order_id");
        builder.HasIndex(task => new { task.WorkOrderId, task.ClientKey })
            .IsUnique()
            .HasFilter("client_key IS NOT NULL")
            .HasDatabaseName("ux_repair_tasks_work_order_client_key");
        builder.HasOne<WorkOrder>()
            .WithMany()
            .HasForeignKey(task => task.WorkOrderId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static string ToDatabaseStatus(RepairTaskStatus status) => RepairTask.ToApiStatus(status);

    private static RepairTaskStatus FromDatabaseStatus(string value) => value switch
    {
        "PLANNED" => RepairTaskStatus.Planned,
        "IN_PROGRESS" => RepairTaskStatus.InProgress,
        "COMPLETED" => RepairTaskStatus.Completed,
        "CANCELLED" => RepairTaskStatus.Cancelled,
        _ => throw new InvalidOperationException($"Unknown repair task status '{value}'.")
    };
}
