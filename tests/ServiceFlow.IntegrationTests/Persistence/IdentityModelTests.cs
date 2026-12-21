using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class IdentityModelTests
{
    [Fact]
    public void Maps_identity_and_branch_entities_to_er_names_without_passkeys()
    {
        var options = new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql("Host=localhost;Database=serviceflow_model_only;Username=unused;Password=unused")
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;

        using var context = new ServiceFlowDbContext(options);
        var model = context.Model;

        Assert.Equal("users", model.FindEntityType(typeof(ServiceFlowUser))!.GetTableName());
        Assert.Equal("roles", model.FindEntityType(typeof(ServiceFlowRole))!.GetTableName());
        Assert.Equal("branches", model.FindEntityType(typeof(Branch))!.GetTableName());
        Assert.Equal("user_branch_access", model.FindEntityType(typeof(UserBranchAccess))!.GetTableName());
        Assert.True(model.FindEntityType(typeof(ServiceFlowUser))!.FindProperty(nameof(ServiceFlowUser.Id))!.ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAdd);
        Assert.True(model.FindEntityType(typeof(ServiceFlowRole))!.FindProperty(nameof(ServiceFlowRole.Id))!.ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAdd);
        Assert.True(model.FindEntityType(typeof(Branch))!.FindProperty(nameof(Branch.Id))!.ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAdd);
        Assert.Equal("user_roles", model.FindEntityType(typeof(IdentityUserRole<Guid>))!.GetTableName());
        Assert.Equal("user_claims", model.FindEntityType(typeof(IdentityUserClaim<Guid>))!.GetTableName());
        Assert.Equal("role_claims", model.FindEntityType(typeof(IdentityRoleClaim<Guid>))!.GetTableName());
        Assert.Equal("user_logins", model.FindEntityType(typeof(IdentityUserLogin<Guid>))!.GetTableName());
        Assert.Equal("user_tokens", model.FindEntityType(typeof(IdentityUserToken<Guid>))!.GetTableName());

        Assert.Null(model.FindEntityType(typeof(IdentityUserPasskey<Guid>)));
        Assert.DoesNotContain(
            model.GetEntityTypes(),
            entityType => entityType.GetTableName()?.StartsWith("AspNet", StringComparison.Ordinal) == true);

        var userClaimId = model.FindEntityType(typeof(IdentityUserClaim<Guid>))!
            .FindProperty(nameof(IdentityUserClaim<Guid>.Id));
        var roleClaimId = model.FindEntityType(typeof(IdentityRoleClaim<Guid>))!
            .FindProperty(nameof(IdentityRoleClaim<Guid>.Id));

        Assert.Equal(typeof(int), userClaimId!.ClrType);
        Assert.Equal(typeof(int), roleClaimId!.ClrType);

        var user = model.FindEntityType(typeof(ServiceFlowUser))!;
        Assert.Equal("full_name", user.FindProperty(nameof(ServiceFlowUser.DisplayName))!.GetColumnName());
        Assert.Equal("lockout_end_utc", user.FindProperty(nameof(ServiceFlowUser.LockoutEnd))!.GetColumnName());
        Assert.True(user.FindProperty(nameof(ServiceFlowUser.ConcurrencyStamp))!.IsConcurrencyToken);

        var role = model.FindEntityType(typeof(ServiceFlowRole))!;
        Assert.Equal("code", role.FindProperty(nameof(ServiceFlowRole.Code))!.GetColumnName());
        Assert.Equal("name", role.FindProperty(nameof(ServiceFlowRole.Name))!.GetColumnName());
        Assert.NotSame(
            role.FindProperty(nameof(ServiceFlowRole.Code)),
            role.FindProperty(nameof(ServiceFlowRole.Name)));
        Assert.True(role.FindProperty(nameof(ServiceFlowRole.ConcurrencyStamp))!.IsConcurrencyToken);

        // The standard Identity entity types have no CLR navigation collections in this model.
        Assert.Empty(model.FindEntityType(typeof(ServiceFlowUser))!.GetNavigations());
        Assert.Empty(model.FindEntityType(typeof(ServiceFlowRole))!.GetNavigations());

        Assert.All(model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()),
            foreignKey => Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior));
    }

    [Fact]
    public void Maps_the_G5_record_contract_and_registers_its_migration_after_persisted_identity()
    {
        var options = new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql("Host=localhost;Database=serviceflow_model_only;Username=unused;Password=unused")
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;

        using var context = new ServiceFlowDbContext(options);
        var entity = context.Model.FindEntityType(typeof(ClientIdempotencyRecord));
        Assert.NotNull(entity);
        Assert.Equal("client_idempotency_records", entity!.GetTableName());
        Assert.Null(entity.FindProperty("State"));
        Assert.Equal("jsonb", entity.FindProperty(nameof(ClientIdempotencyRecord.ResponseHeaders))!.GetColumnType());
        Assert.Equal("bytea", entity.FindProperty(nameof(ClientIdempotencyRecord.KeyHash))!.GetColumnType());
        Assert.Equal("bytea", entity.FindProperty(nameof(ClientIdempotencyRecord.Fingerprint))!.GetColumnType());

        // EF Core 10 keeps relational check-constraint metadata in the design-time model.
        var designEntity = context.GetService<IDesignTimeModel>().Model
            .FindEntityType(typeof(ClientIdempotencyRecord))!;
        var checkNames = designEntity.GetCheckConstraints()
            .Select(constraint => constraint.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("ck_client_idempotency_records_scope_branch", checkNames);
        Assert.Contains("ck_client_idempotency_records_method", checkNames);
        Assert.Contains("ck_client_idempotency_records_key_hash", checkNames);
        Assert.Contains("ck_client_idempotency_records_fingerprint", checkNames);
        Assert.Contains("ck_client_idempotency_records_response_status", checkNames);
        Assert.Contains("ck_client_idempotency_records_response_body", checkNames);
        Assert.Contains("ck_client_idempotency_records_response_headers", checkNames);
        Assert.Contains("ck_client_idempotency_records_endpoint", checkNames);
        Assert.Contains("ck_client_idempotency_records_expires_at", checkNames);
        Assert.Contains("ck_client_idempotency_records_resource_pair", checkNames);

        var branchIndex = entity.GetIndexes().Single(index => index.GetDatabaseName() == "ux_client_idempotency_records_branch");
        Assert.True(branchIndex.IsUnique);
        Assert.Equal("scope_kind = 'BRANCH'", branchIndex.GetFilter());
        var globalIndex = entity.GetIndexes().Single(index => index.GetDatabaseName() == "ux_client_idempotency_records_global");
        Assert.True(globalIndex.IsUnique);
        Assert.Equal("scope_kind = 'GLOBAL'", globalIndex.GetFilter());
        Assert.Contains(entity.GetIndexes(), index => index.GetDatabaseName() == "ix_client_idempotency_records_expires_at");

        var migrations = context.Database.GetMigrations().ToArray();
        Assert.Contains("20261213120000_AddPersistedIdentityAndBranches", migrations);
        Assert.Contains("20261213130000_AddClientIdempotencyRecords", migrations);
        Assert.True(
            Array.IndexOf(migrations, "20261213120000_AddPersistedIdentityAndBranches") <
            Array.IndexOf(migrations, "20261213130000_AddClientIdempotencyRecords"));
    }
}
