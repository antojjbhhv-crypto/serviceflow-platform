using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Identity;

namespace ServiceFlow.Infrastructure.Persistence.Configurations.Operations;

public sealed class CustomerUserAccountConfiguration : IEntityTypeConfiguration<CustomerUserAccount>
{
    public void Configure(EntityTypeBuilder<CustomerUserAccount> builder)
    {
        builder.ToTable("customer_user_accounts");
        builder.HasKey(item => item.UserId);
        builder.Property(item => item.CustomerId).HasColumnName("customer_id");
        builder.Property(item => item.UserId).HasColumnName("user_id");
        builder.Property(item => item.ContactId).HasColumnName("contact_id");
        builder.Property(item => item.Status).HasColumnName("status").HasDefaultValue("ACTIVE").IsRequired();
        builder.Property(item => item.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(item => new { item.CustomerId, item.UserId }).IsUnique();
        builder.HasIndex(item => item.ContactId).IsUnique().HasDatabaseName("ux_customer_user_accounts_contact_id");
        builder.HasOne<CustomerContact>()
            .WithMany()
            .HasForeignKey(item => new { item.CustomerId, item.ContactId })
            .HasPrincipalKey(contact => new { contact.CustomerId, contact.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(item => item.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
