using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Domain.Equipment;

namespace ServiceFlow.Infrastructure.Persistence.Configurations.Equipment;

public sealed class EquipmentModelConfiguration : IEntityTypeConfiguration<EquipmentModel>
{
    public void Configure(EntityTypeBuilder<EquipmentModel> builder)
    {
        builder.ToTable("equipment_models", table =>
        {
            table.HasCheckConstraint(
                "ck_equipment_models_manufacturer_not_empty",
                EquipmentCheckExpressions.NotBlank("manufacturer"));
            table.HasCheckConstraint(
                "ck_equipment_models_model_name_not_empty",
                EquipmentCheckExpressions.NotBlank("model_name"));
        });

        builder.HasKey(model => model.Id);

        builder.Property(model => model.Id)
            .HasColumnName("id");

        builder.Property(model => model.CategoryId)
            .HasColumnName("category_id")
            .IsRequired();

        builder.Property(model => model.Manufacturer)
            .HasColumnName("manufacturer")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(model => model.ModelName)
            .HasColumnName("model_name")
            .HasColumnType("text")
            .IsRequired();

        builder.Property(model => model.Specifications)
            .HasColumnName("specifications")
            .HasColumnType("jsonb");

        builder.Property(model => model.IsActive)
            .HasColumnName("is_active")
            .IsRequired()
            .HasDefaultValue(true);

        builder.HasIndex(model => new { model.Manufacturer, model.ModelName })
            .IsUnique();

        builder.HasOne<EquipmentCategory>()
            .WithMany()
            .HasForeignKey(model => model.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
