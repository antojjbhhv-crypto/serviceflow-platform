using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Domain.Operations;

namespace ServiceFlow.Infrastructure.Persistence.Configurations.Operations;

public sealed class CustomerContactConfiguration : IEntityTypeConfiguration<CustomerContact>
{
    public void Configure(EntityTypeBuilder<CustomerContact> builder)
    {
        builder.ToTable("customer_contacts");
        builder.HasKey(contact => contact.Id);
        builder.Property(contact => contact.Id).HasColumnName("id");
        builder.Property(contact => contact.CustomerId).HasColumnName("customer_id").IsRequired();
        builder.Property(contact => contact.FullName).HasColumnName("full_name").IsRequired();
        builder.Property(contact => contact.Email).HasColumnName("email");
        builder.Property(contact => contact.Phone).HasColumnName("phone");
        builder.Property(contact => contact.Position).HasColumnName("position");
        builder.Property(contact => contact.IsPrimary).HasColumnName("is_primary");
        builder.Property(contact => contact.Status).HasColumnName("status").HasDefaultValue("ACTIVE").IsRequired();
        builder.Property(contact => contact.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(contact => contact.CustomerId);
        builder.HasIndex(contact => contact.CustomerId, "ux_customer_contacts_primary")
            .IsUnique()
            .HasFilter("is_primary = true");
        builder.HasAlternateKey(contact => new { contact.CustomerId, contact.Id });
        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(contact => contact.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
