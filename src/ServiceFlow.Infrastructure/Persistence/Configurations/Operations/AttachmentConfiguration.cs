using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Identity;

namespace ServiceFlow.Infrastructure.Persistence.Configurations.Operations;

public sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    private const string FileNameNotEmptyCheck =
        @"btrim(file_name, E'\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000') <> ''";

    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("attachments", table =>
        {
            table.HasCheckConstraint(
                "ck_attachments_entity_type",
                "entity_type IN ('ServiceRequest','WorkOrder','Diagnostic')");
            table.HasCheckConstraint(
                "ck_attachments_content_type",
                "content_type IN ('application/pdf','image/png','image/jpeg')");
            table.HasCheckConstraint(
                "ck_attachments_size_bytes",
                "size_bytes > 0 AND size_bytes <= 10485760");
            table.HasCheckConstraint(
                "ck_attachments_file_name_not_empty",
                FileNameNotEmptyCheck);
        });
        builder.HasKey(attachment => attachment.Id);
        builder.Property(attachment => attachment.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(attachment => attachment.EntityType).HasColumnName("entity_type").IsRequired();
        builder.Property(attachment => attachment.EntityId).HasColumnName("entity_id").IsRequired();
        builder.Property(attachment => attachment.FileName)
            .HasColumnName("file_name")
            .HasMaxLength(Attachment.MaxFileNameLength)
            .IsRequired();
        builder.Property(attachment => attachment.ContentType)
            .HasColumnName("content_type")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(attachment => attachment.SizeBytes).HasColumnName("size_bytes").IsRequired();
        builder.Property(attachment => attachment.StorageKey)
            .HasColumnName("storage_key")
            .HasMaxLength(Attachment.MaxStorageKeyLength)
            .IsRequired();
        builder.Property(attachment => attachment.UploadedBy).HasColumnName("uploaded_by").IsRequired();
        builder.Property(attachment => attachment.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.HasIndex(attachment => new { attachment.EntityType, attachment.EntityId })
            .HasDatabaseName("ix_attachments_entity");
        builder.HasIndex(attachment => attachment.StorageKey)
            .IsUnique()
            .HasDatabaseName("ux_attachments_storage_key");
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(attachment => attachment.UploadedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
