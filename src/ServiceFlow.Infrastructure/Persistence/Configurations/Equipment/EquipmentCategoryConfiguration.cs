using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Domain.Equipment;

namespace ServiceFlow.Infrastructure.Persistence.Configurations.Equipment;

public sealed class EquipmentCategoryConfiguration : IEntityTypeConfiguration<EquipmentCategory>
{
    public void Configure(EntityTypeBuilder<EquipmentCategory> builder)
    {
        builder.ToTable("equipment_categories", table =>
        {
            table.HasCheckConstraint(
                "ck_equipment_categories_code_not_empty",
                EquipmentCheckExpressions.NotBlank("code"));
            table.HasCheckConstraint(
                "ck_equipment_categories_name_not_empty",
                EquipmentCheckExpressions.NotBlank("name"));
        });

        builder.HasKey(category => category.Id);

        builder.Property(category => category.Id)
            .HasColumnName("id");

        builder.Property(category => category.ParentId)
            .HasColumnName("parent_id");

        builder.Property(category => category.Code)
            .HasColumnName("code")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(category => category.Name)
            .HasColumnName("name")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(category => category.IsActive)
            .HasColumnName("is_active")
            .IsRequired()
            .HasDefaultValue(true);

        builder.HasIndex(category => category.Code)
            .IsUnique()
            .HasDatabaseName("ux_equipment_categories_code");

        builder.HasOne<EquipmentCategory>()
            .WithMany()
            .HasForeignKey(category => category.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
