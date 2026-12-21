using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations;

internal static class PersistedIdentityModelSnapshotDefinition
{
    internal static void Build(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.0")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.Branch", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid").HasColumnName("id");
            b.Property<string>("Code").IsRequired().HasColumnType("text").HasColumnName("code");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone").HasColumnName("created_at");
            b.Property<string>("DisplayTimezone").IsRequired().HasColumnType("text").HasColumnName("display_timezone");
            b.Property<bool>("IsActive").ValueGeneratedOnAdd().HasColumnType("boolean").HasDefaultValue(true).HasColumnName("is_active");
            b.Property<string>("Name").IsRequired().HasColumnType("text").HasColumnName("name");
            b.HasKey("Id");
            b.HasIndex("Code").IsUnique().HasDatabaseName("ux_branches_code");
            b.ToTable("branches", (string)null);
        });

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.ServiceFlowRole", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid").HasColumnName("id");
            b.Property<string>("Code").IsRequired().HasColumnType("text").HasColumnName("code");
            b.Property<string>("ConcurrencyStamp").IsConcurrencyToken().HasColumnType("text").HasColumnName("concurrency_stamp");
            b.Property<string>("Name").HasMaxLength(256).HasColumnType("text").HasColumnName("name");
            b.Property<string>("NormalizedName").HasMaxLength(256).HasColumnType("text").HasColumnName("normalized_name");
            b.HasKey("Id");
            b.HasIndex("Code").IsUnique().HasDatabaseName("ux_roles_code");
            b.HasIndex("NormalizedName").IsUnique().HasDatabaseName("ux_roles_normalized_name");
            b.ToTable("roles", (string)null);
        });

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid").HasColumnName("id");
            b.Property<int>("AccessFailedCount").HasColumnType("integer").HasColumnName("access_failed_count");
            b.Property<Guid?>("BranchId").HasColumnType("uuid").HasColumnName("branch_id");
            b.Property<string>("ConcurrencyStamp").IsConcurrencyToken().HasColumnType("text").HasColumnName("concurrency_stamp");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone").HasColumnName("created_at");
            b.Property<string>("DisplayName").IsRequired().HasColumnType("text").HasColumnName("full_name");
            b.Property<string>("Email").HasMaxLength(256).HasColumnType("text").HasColumnName("email");
            b.Property<bool>("EmailConfirmed").HasColumnType("boolean").HasColumnName("email_confirmed");
            b.Property<bool>("LockoutEnabled").HasColumnType("boolean").HasColumnName("lockout_enabled");
            b.Property<DateTimeOffset?>("LockoutEnd").HasColumnType("timestamp with time zone").HasColumnName("lockout_end_utc");
            b.Property<string>("NormalizedEmail").HasMaxLength(256).HasColumnType("text").HasColumnName("normalized_email");
            b.Property<string>("NormalizedUserName").HasMaxLength(256).HasColumnType("text").HasColumnName("normalized_user_name");
            b.Property<string>("PasswordHash").HasColumnType("text").HasColumnName("password_hash");
            b.Property<string>("PhoneNumber").HasColumnType("text").HasColumnName("phone_number");
            b.Property<bool>("PhoneNumberConfirmed").HasColumnType("boolean").HasColumnName("phone_number_confirmed");
            b.Property<string>("SecurityStamp").HasColumnType("text").HasColumnName("security_stamp");
            b.Property<string>("Status").IsRequired().HasColumnType("text").HasColumnName("status");
            b.Property<bool>("TwoFactorEnabled").HasColumnType("boolean").HasColumnName("two_factor_enabled");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone").HasColumnName("updated_at");
            b.Property<string>("UserName").HasMaxLength(256).HasColumnType("text").HasColumnName("user_name");
            b.HasKey("Id");
            b.HasIndex("BranchId");
            b.HasIndex("Email").IsUnique().HasDatabaseName("ux_users_email");
            b.HasIndex("NormalizedEmail").IsUnique().HasDatabaseName("ux_users_normalized_email");
            b.HasIndex("NormalizedUserName").IsUnique().HasDatabaseName("ux_users_normalized_user_name");
            b.HasIndex("UserName").IsUnique().HasDatabaseName("ux_users_user_name");
            b.ToTable("users", (string)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRoleClaim<System.Guid>", b =>
        {
            b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("integer").HasColumnName("id");
            b.Property<string>("ClaimType").HasColumnType("text").HasColumnName("claim_type");
            b.Property<string>("ClaimValue").HasColumnType("text").HasColumnName("claim_value");
            b.Property<Guid>("RoleId").HasColumnType("uuid").HasColumnName("role_id");
            b.HasKey("Id");
            b.HasIndex("RoleId");
            b.ToTable("role_claims", (string)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserClaim<System.Guid>", b =>
        {
            b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("integer").HasColumnName("id");
            b.Property<string>("ClaimType").HasColumnType("text").HasColumnName("claim_type");
            b.Property<string>("ClaimValue").HasColumnType("text").HasColumnName("claim_value");
            b.Property<Guid>("UserId").HasColumnType("uuid").HasColumnName("user_id");
            b.HasKey("Id");
            b.HasIndex("UserId");
            b.ToTable("user_claims", (string)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserLogin<System.Guid>", b =>
        {
            b.Property<string>("LoginProvider").HasMaxLength(128).HasColumnType("text").HasColumnName("login_provider");
            b.Property<string>("ProviderKey").HasMaxLength(128).HasColumnType("text").HasColumnName("provider_key");
            b.Property<string>("ProviderDisplayName").HasColumnType("text").HasColumnName("provider_display_name");
            b.Property<Guid>("UserId").HasColumnType("uuid").HasColumnName("user_id");
            b.HasKey("LoginProvider", "ProviderKey");
            b.HasIndex("UserId");
            b.ToTable("user_logins", (string)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserRole<System.Guid>", b =>
        {
            b.Property<Guid>("UserId").HasColumnType("uuid").HasColumnName("user_id");
            b.Property<Guid>("RoleId").HasColumnType("uuid").HasColumnName("role_id");
            b.HasKey("UserId", "RoleId");
            b.HasIndex("RoleId");
            b.ToTable("user_roles", (string)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserToken<System.Guid>", b =>
        {
            b.Property<Guid>("UserId").HasColumnType("uuid").HasColumnName("user_id");
            b.Property<string>("LoginProvider").HasMaxLength(128).HasColumnType("text").HasColumnName("login_provider");
            b.Property<string>("Name").HasMaxLength(128).HasColumnType("text").HasColumnName("name");
            b.Property<string>("Value").HasColumnType("text").HasColumnName("value");
            b.HasKey("UserId", "LoginProvider", "Name");
            b.ToTable("user_tokens", (string)null);
        });

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.UserBranchAccess", b =>
        {
            b.Property<Guid>("UserId").HasColumnType("uuid").HasColumnName("user_id");
            b.Property<Guid>("BranchId").HasColumnType("uuid").HasColumnName("branch_id");
            b.Property<string>("AccessScope").HasColumnType("text").HasColumnName("access_scope");
            b.Property<DateTimeOffset>("GrantedAt").HasColumnType("timestamp with time zone").HasColumnName("granted_at");
            b.HasKey("UserId", "BranchId");
            b.HasIndex("BranchId");
            b.ToTable("user_branch_access", (string)null);
        });

        modelBuilder.Entity("ServiceFlow.Domain.Equipment.EquipmentCategory", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid").HasColumnName("id");
            b.Property<string>("Code").IsRequired().HasColumnType("text").HasColumnName("code");
            b.Property<bool>("IsActive").ValueGeneratedOnAdd().HasColumnType("boolean").HasDefaultValue(true).HasColumnName("is_active");
            b.Property<string>("Name").IsRequired().HasColumnType("text").HasColumnName("name");
            b.Property<Guid?>("ParentId").HasColumnType("uuid").HasColumnName("parent_id");
            b.HasKey("Id");
            b.HasIndex("ParentId");
            b.ToTable("equipment_categories", (string)null);
        });

        modelBuilder.Entity("ServiceFlow.Domain.Equipment.EquipmentModel", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid").HasColumnName("id");
            b.Property<Guid>("CategoryId").HasColumnType("uuid").HasColumnName("category_id");
            b.Property<bool>("IsActive").ValueGeneratedOnAdd().HasColumnType("boolean").HasDefaultValue(true).HasColumnName("is_active");
            b.Property<string>("Manufacturer").IsRequired().HasColumnType("text").HasColumnName("manufacturer");
            b.Property<string>("ModelName").IsRequired().HasColumnType("text").HasColumnName("model_name");
            b.Property<string>("Specifications").HasColumnType("jsonb").HasColumnName("specifications");
            b.HasKey("Id");
            b.HasIndex("CategoryId");
            b.HasIndex("Manufacturer", "ModelName").IsUnique();
            b.ToTable("equipment_models", (string)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRoleClaim<System.Guid>", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowRole", null)
                .WithMany()
                .HasForeignKey("RoleId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserClaim<System.Guid>", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserLogin<System.Guid>", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserRole<System.Guid>", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowRole", null)
                .WithMany()
                .HasForeignKey("RoleId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserToken<System.Guid>", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.Branch", null)
                .WithMany()
                .HasForeignKey("BranchId")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity("ServiceFlow.Infrastructure.Identity.UserBranchAccess", b =>
        {
            b.HasOne("ServiceFlow.Infrastructure.Identity.Branch", null)
                .WithMany()
                .HasForeignKey("BranchId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("ServiceFlow.Infrastructure.Identity.ServiceFlowUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("ServiceFlow.Domain.Equipment.EquipmentCategory", b =>
        {
            b.HasOne("ServiceFlow.Domain.Equipment.EquipmentCategory", null)
                .WithMany()
                .HasForeignKey("ParentId")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity("ServiceFlow.Domain.Equipment.EquipmentModel", b =>
        {
            b.HasOne("ServiceFlow.Domain.Equipment.EquipmentCategory", null)
                .WithMany()
                .HasForeignKey("CategoryId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

    }
}
