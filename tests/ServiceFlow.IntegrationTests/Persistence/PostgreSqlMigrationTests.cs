using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ServiceFlow.IntegrationTests.Persistence;

public sealed class PostgreSqlMigrationTests
{
    [PostgresFact]
    public async Task All_migrations_apply_in_order_and_roll_back_on_disposable_database()
    {
        await using var database = await DisposablePostgresDatabase.CreateAsync();
        await using var context = database.CreateContext();

        var migrationIds = context.Database.GetMigrations().ToArray();
        Assert.Equal(
            new[]
            {
                "20261211075239_InitialCreate",
                "20261212105235_AddEquipmentCatalogActivity",
                "20261213120000_AddPersistedIdentityAndBranches",
                "20261213130000_AddClientIdempotencyRecords",
                "20261214000409_AddOperationsLifecycle",
                "20261214121039_AddActiveReservationIndex",
                "20261214124209_AddCustomerUserAccounts",
                "20261214164601_AddCustomerContacts",
                "20261215090000_AddCustomerBranchImmutability",
                "20261215120000_S21CustomerContactAccountPersistence",
                "20261216103210_S21UnicodeWhitespaceNameCheck",
                "20261216152423_S22AssetStatusOutOfService",
                "20261216154702_S23EquipmentPersistence",
                "20261217120000_S31BusinessNumberSequences",
                "20261217133719_S32ServiceRequestContactReasons",
                "20261217151911_S41EstimatePersistence",
                "20261217154131_S42DiagnosticPersistence",
                "20261217160955_S51AppointmentPersistence",
                "20261217162317_S81Notifications",
                "20261217163513_S52WorkLogPersistence",
                "20261217164000_S53RepairTaskPersistence",
                "20261217175600_S71WorkOrderCancellationMetadata",
                "20261217180000_S72SystemActor",
                "20261217183500_S45EstimateTerms",
                "20261217185000_S71ReworkReason",
                "20261218032420_S82AuditHardening",
                "20261218051433_S85Attachments",
                "20261218052049_S86RetentionPii"
            },
            migrationIds);

        await context.Database.MigrateAsync();

        var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(migrationIds, appliedMigrations);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());

        var requiredTablesExist = await context.Database.SqlQueryRaw<bool>("""
            SELECT
                to_regclass('public.equipment_categories') IS NOT NULL
                AND to_regclass('public.equipment_models') IS NOT NULL
                AND to_regclass('public.branches') IS NOT NULL
                AND to_regclass('public.users') IS NOT NULL
                AND to_regclass('public.roles') IS NOT NULL
                AND to_regclass('public.user_roles') IS NOT NULL
                AND to_regclass('public.user_claims') IS NOT NULL
                AND to_regclass('public.role_claims') IS NOT NULL
                AND to_regclass('public.user_logins') IS NOT NULL
                AND to_regclass('public.user_tokens') IS NOT NULL
                AND to_regclass('public.user_branch_access') IS NOT NULL
                AND to_regclass('public.client_idempotency_records') IS NOT NULL
                AND to_regclass('public.customers') IS NOT NULL
                AND to_regclass('public.assets') IS NOT NULL
                AND to_regclass('public.service_requests') IS NOT NULL
                AND to_regclass('public.work_orders') IS NOT NULL
                AND to_regclass('public.parts') IS NOT NULL
                AND to_regclass('public.part_reservations') IS NOT NULL
                AND to_regclass('public.audit_logs') IS NOT NULL
                AND to_regclass('public.outbox_events') IS NOT NULL
                AND to_regclass('public.customer_user_accounts') IS NOT NULL
                AND to_regclass('public.customer_contacts') IS NOT NULL
                AND to_regclass('public.business_number_sequences') IS NOT NULL
                AND to_regclass('public.estimates') IS NOT NULL
                AND to_regclass('public.estimate_items') IS NOT NULL
                AND to_regclass('public.diagnostics') IS NOT NULL
                AND to_regclass('public.appointments') IS NOT NULL
                AND to_regclass('public.notifications') IS NOT NULL
                AND to_regclass('public.work_logs') IS NOT NULL
                AND to_regclass('public.repair_tasks') IS NOT NULL
                AND EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'service_requests'
                      AND column_name = 'customer_contact_id' AND is_nullable = 'YES')
                AND EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'service_requests'
                      AND column_name = 'closed_reason' AND is_nullable = 'NO')
                AND EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'service_requests'
                      AND column_name = 'reopened_reason' AND is_nullable = 'NO')
                AND (SELECT count(*)::int FROM information_schema.columns
                     WHERE table_schema = 'public' AND table_name = 'work_orders'
                       AND column_name IN ('cancel_initiator','cancel_reason_code','cancel_reason','cancelled_by','cancelled_at')) = 5
                AND EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'work_orders'
                      AND column_name = 'cancel_reason' AND is_nullable = 'YES')
                AND to_regclass('public.aspnetuserpasskeys') IS NULL AS "Value"
            """).SingleAsync();
        Assert.True(requiredTablesExist);

        var requiredIndexesExist = await context.Database.SqlQueryRaw<bool>("""
            SELECT
                EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ux_client_idempotency_records_branch')
                AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ux_client_idempotency_records_global')
                AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ix_client_idempotency_records_expires_at')
                AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ux_part_reservations_active')
                AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ux_customer_user_accounts_contact_id')
                AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ux_customer_contacts_primary')
                AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'IX_work_orders_cancelled_by')
                AND EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'ux_repair_tasks_work_order_client_key' AND indexdef LIKE '%UNIQUE%' AND indexdef LIKE '%client_key IS NOT NULL%')
                AND NOT EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'IX_customer_user_accounts_user_id') AS "Value"
            """).SingleAsync();
        Assert.True(requiredIndexesExist);

        var s21SchemaIsPresent = await context.Database.SqlQueryRaw<bool>("""
            SELECT
                (SELECT count(*)::int FROM information_schema.columns
                 WHERE table_schema = 'public' AND table_name = 'customers'
                   AND column_name IN ('kind', 'archived_at', 'archived_by', 'archive_reason')) = 4
                AND (SELECT count(*)::int FROM information_schema.columns
                     WHERE table_schema = 'public' AND table_name = 'customer_contacts'
                       AND column_name = 'status') = 1
                AND (SELECT count(*)::int FROM information_schema.columns
                     WHERE table_schema = 'public' AND table_name = 'customer_user_accounts'
                       AND column_name = 'status') = 1
                AND (
                    SELECT string_agg(a.attname, ',' ORDER BY a.attname)
                    FROM pg_constraint c
                    CROSS JOIN LATERAL unnest(c.conkey) AS k(attnum)
                    JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = k.attnum
                    WHERE c.conrelid = 'public.customer_user_accounts'::regclass
                      AND c.contype = 'p'
                ) = 'user_id' AS "Value"
            """).SingleAsync();
        Assert.True(s21SchemaIsPresent);

        var unicodeWhitespaceCheck = await context.Database.SqlQueryRaw<bool>("""
            SELECT (pg_get_constraintdef(oid) LIKE '%btrim%') AS "Value"
            FROM pg_constraint
            WHERE conrelid = 'public.customers'::regclass
              AND conname = 'ck_customers_name_not_empty'
              AND contype = 'c'
            """).SingleAsync();
        Assert.True(unicodeWhitespaceCheck);

        var assetStatusCheck = await context.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (
                SELECT 1
                FROM pg_constraint
                WHERE conrelid = 'public.assets'::regclass
                  AND conname = 'ck_assets_status'
                  AND contype = 'c'
                  AND pg_get_constraintdef(oid) LIKE '%OUT_OF_SERVICE%'
            ) AS "Value"
            """).SingleAsync();
        Assert.True(assetStatusCheck);

        var systemActorExists = await context.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (
                SELECT 1 FROM users
                WHERE id = '00000000-0000-0000-0000-000000000001'
                  AND user_name = 'system'
                  AND normalized_user_name = 'SYSTEM'
                  AND status = 'ACTIVE'
                  AND branch_id IS NULL
                  AND password_hash IS NULL
                  AND NOT EXISTS (SELECT 1 FROM user_roles WHERE user_id = users.id)
            ) AS "Value"
            """).SingleAsync();
        Assert.True(systemActorExists);

        var cancellationMetadataCheck = await context.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (
                SELECT 1 FROM pg_constraint
                WHERE conrelid = 'public.work_orders'::regclass
                  AND conname = 'ck_work_orders_cancellation_metadata'
                  AND contype = 'c'
                  AND pg_get_constraintdef(oid) LIKE '%cancel_initiator%'
            ) AS "Value"
            """).SingleAsync();
        Assert.True(cancellationMetadataCheck);

        var cancellationActorForeignKey = await context.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (
                SELECT 1 FROM pg_constraint
                WHERE conrelid = 'public.work_orders'::regclass
                  AND conname = 'FK_work_orders_users_cancelled_by'
                  AND contype = 'f'
            ) AS "Value"
            """).SingleAsync();
        Assert.True(cancellationActorForeignKey);

        var repairTaskChecks = await context.Database.SqlQueryRaw<bool>("""
            SELECT (
                (SELECT count(*)::int FROM pg_constraint
                 WHERE conrelid = 'public.repair_tasks'::regclass AND contype = 'c'
                   AND conname IN ('ck_repair_tasks_status','ck_repair_tasks_planned_hours','ck_repair_tasks_actual_hours','ck_repair_tasks_description_not_empty','ck_repair_tasks_client_key')) = 5
                AND EXISTS (SELECT 1 FROM pg_constraint
                            WHERE conrelid = 'public.repair_tasks'::regclass AND conname = 'ck_repair_tasks_status'
                              AND pg_get_constraintdef(oid) LIKE '%PLANNED%' AND pg_get_constraintdef(oid) LIKE '%CANCELLED%')
                AND EXISTS (SELECT 1 FROM pg_constraint
                            WHERE conrelid = 'public.repair_tasks'::regclass AND conname = 'FK_repair_tasks_work_orders_work_order_id'
                              AND confdeltype = 'r')
            ) AS "Value"
            """).SingleAsync();
        Assert.True(repairTaskChecks);

        var estimateG9Schema = await context.Database.SqlQueryRaw<bool>("""
            SELECT (
                (SELECT count(*)::int FROM information_schema.columns
                 WHERE table_schema = 'public' AND table_name = 'estimates'
                   AND column_name IN ('tax_rate','tax_amount','total_with_tax') AND is_nullable = 'NO') = 3
                AND EXISTS (SELECT 1 FROM pg_constraint
                            WHERE conrelid = 'public.estimates'::regclass AND conname = 'ck_estimates_currency_allowed'
                              AND pg_get_constraintdef(oid) LIKE '%EUR%')
                AND EXISTS (SELECT 1 FROM pg_constraint
                            WHERE conrelid = 'public.estimates'::regclass AND conname = 'ck_estimates_tax_consistency')
                AND NOT EXISTS (SELECT 1 FROM pg_constraint
                                WHERE conrelid = 'public.estimates'::regclass AND conname = 'ck_estimates_currency_format')
            ) AS "Value"
            """).SingleAsync();
        Assert.True(estimateG9Schema);

        var auditHardeningChecks = await context.Database.SqlQueryRaw<bool>("""
            SELECT (
                EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public' AND table_name = 'audit_logs'
                      AND column_name = 'request_id' AND is_nullable = 'NO'
                      AND character_maximum_length = 128)
                AND EXISTS (
                    SELECT 1 FROM pg_trigger
                    WHERE tgname = 'trg_audit_logs_append_only'
                      AND tgrelid = 'public.audit_logs'::regclass
                      AND NOT tgisinternal)
            ) AS "Value"
            """).SingleAsync();
        Assert.True(auditHardeningChecks);

        var attachmentsAndPiiChecks = await context.Database.SqlQueryRaw<bool>("""
            SELECT (
                to_regclass('public.attachments') IS NOT NULL
                AND (SELECT count(*)::int FROM pg_constraint
                     WHERE conrelid = 'public.attachments'::regclass AND contype = 'c'
                       AND conname IN ('ck_attachments_entity_type','ck_attachments_content_type','ck_attachments_size_bytes','ck_attachments_file_name_not_empty')) = 4
                AND EXISTS (SELECT 1 FROM information_schema.columns
                            WHERE table_schema = 'public' AND table_name = 'customers'
                              AND column_name = 'anonymized_at' AND is_nullable = 'YES')
                AND EXISTS (SELECT 1 FROM information_schema.columns
                            WHERE table_schema = 'public' AND table_name = 'customers'
                              AND column_name = 'anonymized_by' AND is_nullable = 'YES')
                AND to_regprocedure('public.purge_expired_audit_logs()') IS NOT NULL
            ) AS "Value"
            """).SingleAsync();
        Assert.True(attachmentsAndPiiChecks);

        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("0");
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync());
    }
}

