using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ServiceFlow.Infrastructure.Identity;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations;

/// <summary>
/// Model snapshot for the G5 migration. The preceding persisted-Identity migration
/// intentionally continues to use PersistedIdentityModelSnapshotDefinition so its
/// historical target model does not include the G5 table.
/// </summary>
internal static class G5ModelSnapshotDefinition
{
    internal static void Build(ModelBuilder modelBuilder)
    {
        PersistedIdentityModelSnapshotDefinition.Build(modelBuilder);

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.ClientIdempotencyRecord", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid").HasColumnName("id");
            b.Property<DateTimeOffset>("CreatedAt")
                .ValueGeneratedOnAdd()
                .HasColumnType("timestamp with time zone")
                .HasDefaultValueSql("clock_timestamp()")
                .HasColumnName("created_at");
            b.Property<string>("Endpoint").IsRequired().HasColumnType("text").HasColumnName("endpoint");
            b.Property<DateTimeOffset>("ExpiresAt").HasColumnType("timestamp with time zone").HasColumnName("expires_at");
            b.Property<byte[]>("Fingerprint").IsRequired().HasColumnType("bytea").HasColumnName("fingerprint");
            b.Property<Guid?>("BranchId").HasColumnType("uuid").HasColumnName("branch_id");
            b.Property<byte[]>("KeyHash").IsRequired().HasColumnType("bytea").HasColumnName("key_hash");
            b.Property<string>("Method").IsRequired().HasColumnType("text").HasColumnName("method");
            b.Property<byte[]>("ResponseBody").IsRequired().HasColumnType("bytea").HasColumnName("response_body");
            b.Property<string>("ResponseHeaders").IsRequired().HasColumnType("jsonb").HasColumnName("response_headers");
            b.Property<int>("ResponseStatus").HasColumnType("integer").HasColumnName("response_status");
            b.Property<Guid>("UserId").HasColumnType("uuid").HasColumnName("user_id");
            b.Property<Guid?>("ResourceId").HasColumnType("uuid").HasColumnName("resource_id");
            b.Property<string>("ResourceType").HasColumnType("text").HasColumnName("resource_type");
            b.Property<string>("ScopeKind").IsRequired().HasColumnType("text").HasColumnName("scope_kind");
            b.HasKey("Id");
            b.HasIndex("ExpiresAt").HasDatabaseName("ix_client_idempotency_records_expires_at");
            b.HasIndex("UserId", "BranchId", "Method", "Endpoint", "KeyHash")
                .IsUnique()
                .HasDatabaseName("ux_client_idempotency_records_branch")
                .HasFilter("scope_kind = 'BRANCH'");
            b.HasIndex("UserId", "Method", "Endpoint", "KeyHash")
                .IsUnique()
                .HasDatabaseName("ux_client_idempotency_records_global")
                .HasFilter("scope_kind = 'GLOBAL'");
            b.ToTable("client_idempotency_records", (string)null, t =>
            {
                t.HasCheckConstraint("ck_client_idempotency_records_scope_branch", "((scope_kind = 'BRANCH' AND branch_id IS NOT NULL) OR (scope_kind = 'GLOBAL' AND branch_id IS NULL))");
                t.HasCheckConstraint("ck_client_idempotency_records_method", "method = 'POST'");
                t.HasCheckConstraint("ck_client_idempotency_records_key_hash", "octet_length(key_hash) = 32");
                t.HasCheckConstraint("ck_client_idempotency_records_fingerprint", "octet_length(fingerprint) = 32");
                t.HasCheckConstraint("ck_client_idempotency_records_response_status", "response_status BETWEEN 200 AND 299");
                t.HasCheckConstraint("ck_client_idempotency_records_response_body", "octet_length(response_body) <= 65536");
                t.HasCheckConstraint("ck_client_idempotency_records_response_headers", "jsonb_typeof(response_headers) = 'array'");
                t.HasCheckConstraint("ck_client_idempotency_records_endpoint", "octet_length(endpoint) BETWEEN 1 AND 2048");
                t.HasCheckConstraint("ck_client_idempotency_records_expires_at", "expires_at = created_at + interval '168 hours'");
                t.HasCheckConstraint("ck_client_idempotency_records_resource_pair", "(resource_type IS NULL) = (resource_id IS NULL)");
            });
        });

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.ClientIdempotencyRecord", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.Branch", null)
                .WithMany()
                .HasForeignKey("BranchId")
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });
    }
}
