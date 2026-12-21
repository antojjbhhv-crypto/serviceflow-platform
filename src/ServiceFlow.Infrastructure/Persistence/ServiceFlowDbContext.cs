using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceFlow.Domain.Equipment;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Identity;

namespace ServiceFlow.Infrastructure.Persistence;

public sealed class ServiceFlowDbContext : IdentityDbContext<ServiceFlowUser, ServiceFlowRole, Guid>
{
    public ServiceFlowDbContext(DbContextOptions<ServiceFlowDbContext> options)
        : base(options)
    {
    }

    public DbSet<EquipmentCategory> EquipmentCategories => Set<EquipmentCategory>();

    public DbSet<EquipmentModel> EquipmentModels => Set<EquipmentModel>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<UserBranchAccess> UserBranchAccess => Set<UserBranchAccess>();

    public DbSet<ClientIdempotencyRecord> ClientIdempotencyRecords => Set<ClientIdempotencyRecord>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Asset> Assets => Set<Asset>();

    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();

    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    public DbSet<WorkLog> WorkLogs => Set<WorkLog>();

    public DbSet<RepairTask> RepairTasks => Set<RepairTask>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<Diagnostic> Diagnostics => Set<Diagnostic>();

    public DbSet<Estimate> Estimates => Set<Estimate>();

    public DbSet<EstimateItem> EstimateItems => Set<EstimateItem>();

    public DbSet<Part> Parts => Set<Part>();

    public DbSet<PartReservation> PartReservations => Set<PartReservation>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();

    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();

    public DbSet<CustomerUserAccount> CustomerUserAccounts => Set<CustomerUserAccount>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureUser(modelBuilder.Entity<ServiceFlowUser>());
        ConfigureRole(modelBuilder.Entity<ServiceFlowRole>());
        ConfigureUserRoles(modelBuilder.Entity<IdentityUserRole<Guid>>());
        ConfigureUserClaims(modelBuilder.Entity<IdentityUserClaim<Guid>>());
        ConfigureRoleClaims(modelBuilder.Entity<IdentityRoleClaim<Guid>>());
        ConfigureUserLogins(modelBuilder.Entity<IdentityUserLogin<Guid>>());
        ConfigureUserTokens(modelBuilder.Entity<IdentityUserToken<Guid>>());
        ConfigureBranches(modelBuilder.Entity<Branch>());
        ConfigureUserBranchAccess(modelBuilder.Entity<UserBranchAccess>());

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ServiceFlowDbContext).Assembly);
    }


    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        UpdateModifiedUserTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        UpdateModifiedUserTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void UpdateModifiedUserTimestamps()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<ServiceFlowUser>()
                     .Where(entry => entry.State == EntityState.Modified))
        {
            entry.Property(user => user.UpdatedAt).CurrentValue = now;
        }
    }

    private static void ConfigureUser(EntityTypeBuilder<ServiceFlowUser> builder)
    {
        builder.ToTable("users");
        builder.HasKey(user => user.Id);

        builder.Property(user => user.Id).HasColumnName("id").HasColumnType("uuid");
        builder.Property(user => user.BranchId).HasColumnName("branch_id").HasColumnType("uuid");
        builder.Property(user => user.Email).HasColumnName("email").HasColumnType("text").HasMaxLength(256);
        builder.Property(user => user.NormalizedEmail).HasColumnName("normalized_email").HasColumnType("text").HasMaxLength(256);
        builder.Property(user => user.UserName).HasColumnName("user_name").HasColumnType("text").HasMaxLength(256);
        builder.Property(user => user.NormalizedUserName).HasColumnName("normalized_user_name").HasColumnType("text").HasMaxLength(256);
        builder.Property(user => user.PhoneNumber).HasColumnName("phone_number").HasColumnType("text");
        builder.Property(user => user.PasswordHash).HasColumnName("password_hash").HasColumnType("text");
        builder.Property(user => user.EmailConfirmed).HasColumnName("email_confirmed");
        builder.Property(user => user.PhoneNumberConfirmed).HasColumnName("phone_number_confirmed");
        builder.Property(user => user.TwoFactorEnabled).HasColumnName("two_factor_enabled");
        builder.Property(user => user.LockoutEnabled).HasColumnName("lockout_enabled");
        builder.Property(user => user.LockoutEnd).HasColumnName("lockout_end_utc").HasColumnType("timestamp with time zone");
        builder.Property(user => user.AccessFailedCount).HasColumnName("access_failed_count");
        builder.Property(user => user.SecurityStamp).HasColumnName("security_stamp").HasColumnType("text");
        builder.Property(user => user.ConcurrencyStamp)
            .HasColumnName("concurrency_stamp")
            .HasColumnType("text")
            .IsConcurrencyToken();
        builder.Property(user => user.DisplayName).HasColumnName("full_name").HasColumnType("text").IsRequired();
        builder.Property(user => user.Status).HasColumnName("status").HasColumnType("text").IsRequired();
        builder.Property(user => user.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(user => user.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone");

        builder.HasIndex(user => user.Email).IsUnique().HasDatabaseName("ux_users_email");
        builder.HasIndex(user => user.NormalizedEmail).IsUnique().HasDatabaseName("ux_users_normalized_email");
        builder.HasIndex(user => user.UserName).IsUnique().HasDatabaseName("ux_users_user_name");
        builder.HasIndex(user => user.NormalizedUserName).IsUnique().HasDatabaseName("ux_users_normalized_user_name");

        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(user => user.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureRole(EntityTypeBuilder<ServiceFlowRole> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(role => role.Id);

        builder.Property(role => role.Id).HasColumnName("id").HasColumnType("uuid");
        builder.Property(role => role.Code).HasColumnName("code").HasColumnType("text").IsRequired();
        builder.Property(role => role.Name).HasColumnName("name").HasColumnType("text").HasMaxLength(256);
        builder.Property(role => role.NormalizedName)
            .HasColumnName("normalized_name")
            .HasColumnType("text")
            .HasMaxLength(256);
        builder.Property(role => role.ConcurrencyStamp)
            .HasColumnName("concurrency_stamp")
            .HasColumnType("text")
            .IsConcurrencyToken();

        builder.HasIndex(role => role.Code).IsUnique().HasDatabaseName("ux_roles_code");
        builder.HasIndex(role => role.NormalizedName).IsUnique().HasDatabaseName("ux_roles_normalized_name");
    }

    private static void ConfigureUserRoles(EntityTypeBuilder<IdentityUserRole<Guid>> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(item => new { item.UserId, item.RoleId });
        builder.Property(item => item.UserId).HasColumnName("user_id").HasColumnType("uuid");
        builder.Property(item => item.RoleId).HasColumnName("role_id").HasColumnType("uuid");

        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceFlowRole>()
            .WithMany()
            .HasForeignKey(item => item.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureUserClaims(EntityTypeBuilder<IdentityUserClaim<Guid>> builder)
    {
        builder.ToTable("user_claims");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(item => item.UserId).HasColumnName("user_id").HasColumnType("uuid");
        builder.Property(item => item.ClaimType).HasColumnName("claim_type").HasColumnType("text");
        builder.Property(item => item.ClaimValue).HasColumnName("claim_value").HasColumnType("text");

        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureRoleClaims(EntityTypeBuilder<IdentityRoleClaim<Guid>> builder)
    {
        builder.ToTable("role_claims");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(item => item.RoleId).HasColumnName("role_id").HasColumnType("uuid");
        builder.Property(item => item.ClaimType).HasColumnName("claim_type").HasColumnType("text");
        builder.Property(item => item.ClaimValue).HasColumnName("claim_value").HasColumnType("text");

        builder.HasOne<ServiceFlowRole>()
            .WithMany()
            .HasForeignKey(item => item.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureUserLogins(EntityTypeBuilder<IdentityUserLogin<Guid>> builder)
    {
        builder.ToTable("user_logins");
        builder.HasKey(item => new { item.LoginProvider, item.ProviderKey });
        builder.Property(item => item.LoginProvider).HasColumnName("login_provider").HasColumnType("text").HasMaxLength(128);
        builder.Property(item => item.ProviderKey).HasColumnName("provider_key").HasColumnType("text").HasMaxLength(128);
        builder.Property(item => item.ProviderDisplayName).HasColumnName("provider_display_name").HasColumnType("text");
        builder.Property(item => item.UserId).HasColumnName("user_id").HasColumnType("uuid");

        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureUserTokens(EntityTypeBuilder<IdentityUserToken<Guid>> builder)
    {
        builder.ToTable("user_tokens");
        builder.HasKey(item => new { item.UserId, item.LoginProvider, item.Name });
        builder.Property(item => item.UserId).HasColumnName("user_id").HasColumnType("uuid");
        builder.Property(item => item.LoginProvider).HasColumnName("login_provider").HasColumnType("text").HasMaxLength(128);
        builder.Property(item => item.Name).HasColumnName("name").HasColumnType("text").HasMaxLength(128);
        builder.Property(item => item.Value).HasColumnName("value").HasColumnType("text");

        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureBranches(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("branches");
        builder.HasKey(branch => branch.Id);

        builder.Property(branch => branch.Id).HasColumnName("id").HasColumnType("uuid");
        builder.Property(branch => branch.Code).HasColumnName("code").HasColumnType("text").IsRequired();
        builder.Property(branch => branch.Name).HasColumnName("name").HasColumnType("text").IsRequired();
        builder.Property(branch => branch.DisplayTimezone).HasColumnName("display_timezone").HasColumnType("text").IsRequired();
        builder.Property(branch => branch.IsActive).HasColumnName("is_active").HasDefaultValue(true).IsRequired();
        builder.Property(branch => branch.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");

        builder.HasIndex(branch => branch.Code).IsUnique().HasDatabaseName("ux_branches_code");
    }

    private static void ConfigureUserBranchAccess(EntityTypeBuilder<UserBranchAccess> builder)
    {
        builder.ToTable("user_branch_access");
        builder.HasKey(item => new { item.UserId, item.BranchId });

        builder.Property(item => item.UserId).HasColumnName("user_id").HasColumnType("uuid");
        builder.Property(item => item.BranchId).HasColumnName("branch_id").HasColumnType("uuid");
        builder.Property(item => item.AccessScope).HasColumnName("access_scope").HasColumnType("text");
        builder.Property(item => item.GrantedAt).HasColumnName("granted_at").HasColumnType("timestamp with time zone");

        builder.HasOne<ServiceFlowUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(item => item.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
