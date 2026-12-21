using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Infrastructure.Identity;

namespace ServiceFlow.Infrastructure.Persistence.Configurations.Identity;

public sealed class ClientIdempotencyRecordConfiguration : IEntityTypeConfiguration<ClientIdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<ClientIdempotencyRecord> builder)
    {
        builder.ToTable("client_idempotency_records", table =>
        {
            table.HasCheckConstraint(
                "ck_client_idempotency_records_scope_branch",
                "((scope_kind = 'BRANCH' AND branch_id IS NOT NULL) OR (scope_kind = 'GLOBAL' AND branch_id IS NULL))");
            table.HasCheckConstraint("ck_client_idempotency_records_method", "method = 'POST'");
            table.HasCheckConstraint("ck_client_idempotency_records_key_hash", "octet_length(key_hash) = 32");
            table.HasCheckConstraint("ck_client_idempotency_records_fingerprint", "octet_length(fingerprint) = 32");
            table.HasCheckConstraint("ck_client_idempotency_records_response_status", "response_status BETWEEN 200 AND 299");
            table.HasCheckConstraint("ck_client_idempotency_records_response_body", "octet_length(response_body) <= 65536");
            table.HasCheckConstraint("ck_client_idempotency_records_response_headers", "jsonb_typeof(response_headers) = 'array'");
            table.HasCheckConstraint("ck_client_idempotency_records_endpoint", "octet_length(endpoint) BETWEEN 1 AND 2048");
            table.HasCheckConstraint("ck_client_idempotency_records_expires_at", "expires_at = created_at + interval '168 hours'");
            table.HasCheckConstraint(
                "ck_client_idempotency_records_resource_pair",
                "(resource_type IS NULL) = (resource_id IS NULL)");
        });

        builder.HasKey(record => record.Id);
        builder.Property(record => record.Id).HasColumnName("id").HasColumnType("uuid");
        builder.Property(record => record.UserId).HasColumnName("user_id").HasColumnType("uuid").IsRequired();
        builder.Property(record => record.ScopeKind).HasColumnName("scope_kind").HasColumnType("text").IsRequired();
        builder.Property(record => record.BranchId).HasColumnName("branch_id").HasColumnType("uuid");
        builder.Property(record => record.Method).HasColumnName("method").HasColumnType("text").IsRequired();
        builder.Property(record => record.Endpoint).HasColumnName("endpoint").HasColumnType("text").IsRequired();
        builder.Property(record => record.KeyHash).HasColumnName("key_hash").HasColumnType("bytea").IsRequired();
        builder.Property(record => record.Fingerprint).HasColumnName("fingerprint").HasColumnType("bytea").IsRequired();
        builder.Property(record => record.ResponseStatus).HasColumnName("response_status").IsRequired();
        builder.Property(record => record.ResponseBody).HasColumnName("response_body").HasColumnType("bytea").IsRequired();
        builder.Property(record => record.ResponseHeaders).HasColumnName("response_headers").HasColumnType("jsonb").IsRequired();
        builder.Property(record => record.ResourceType).HasColumnName("resource_type").HasColumnType("text");
        builder.Property(record => record.ResourceId).HasColumnName("resource_id").HasColumnType("uuid");
        builder.Property(record => record.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamp with time zone")
            .HasDefaultValueSql("clock_timestamp()");
        builder.Property(record => record.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp with time zone");

        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(record => record.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(record => record.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(record => new
            {
                record.UserId,
                record.BranchId,
                record.Method,
                record.Endpoint,
                record.KeyHash
            })
            .IsUnique()
            .HasFilter("scope_kind = 'BRANCH'")
            .HasDatabaseName("ux_client_idempotency_records_branch");

        builder.HasIndex(record => new
            {
                record.UserId,
                record.Method,
                record.Endpoint,
                record.KeyHash
            })
            .IsUnique()
            .HasFilter("scope_kind = 'GLOBAL'")
            .HasDatabaseName("ux_client_idempotency_records_global");

        builder.HasIndex(record => record.ExpiresAt)
            .HasDatabaseName("ix_client_idempotency_records_expires_at");
    }
}
