using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S23EquipmentPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM equipment_categories
                        GROUP BY code
                        HAVING count(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Duplicate equipment_categories.code values prevent unique index creation.'
                            USING ERRCODE = '23505';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM equipment_categories
                        WHERE btrim(code, E'\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000') = ''
                           OR btrim(name, E'\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000') = ''
                    ) THEN
                        RAISE EXCEPTION 'Blank equipment_categories code or name prevents CHECK constraint creation.'
                            USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM equipment_models
                        WHERE btrim(manufacturer, E'\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000') = ''
                           OR btrim(model_name, E'\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000') = ''
                    ) THEN
                        RAISE EXCEPTION 'Blank equipment_models manufacturer or model_name prevents CHECK constraint creation.'
                            USING ERRCODE = '23514';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM assets
                        WHERE equipment_model_id IS NOT NULL
                          AND NOT EXISTS (
                              SELECT 1 FROM equipment_models WHERE equipment_models.id = assets.equipment_model_id
                          )
                    ) THEN
                        RAISE EXCEPTION 'Assets reference missing equipment models.'
                            USING ERRCODE = '23503';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM service_requests AS request
                        INNER JOIN assets AS asset ON asset.id = request.asset_id
                        WHERE asset.customer_id <> request.customer_id
                    ) THEN
                        RAISE EXCEPTION 'Existing service_requests contain asset/customer mismatches.'
                            USING ERRCODE = '23503';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_service_requests_assets_asset_id",
                table: "service_requests");

            migrationBuilder.DropIndex(
                name: "IX_service_requests_asset_id",
                table: "service_requests");

            migrationBuilder.DropIndex(
                name: "IX_service_requests_customer_id",
                table: "service_requests");

            migrationBuilder.AddColumn<string>(
                name: "archive_reason",
                table: "assets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                table: "assets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                table: "assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "inventory_number",
                table: "assets",
                type: "text",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_assets_customer_id_id",
                table: "assets",
                columns: new[] { "customer_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_service_requests_customer_id_asset_id",
                table: "service_requests",
                columns: new[] { "customer_id", "asset_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_equipment_models_manufacturer_not_empty",
                table: "equipment_models",
                sql: "btrim(manufacturer, E'\\u0009\\u000A\\u000B\\u000C\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000\\u2001\\u2002\\u2003\\u2004\\u2005\\u2006\\u2007\\u2008\\u2009\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000') <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "ck_equipment_models_model_name_not_empty",
                table: "equipment_models",
                sql: "btrim(model_name, E'\\u0009\\u000A\\u000B\\u000C\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000\\u2001\\u2002\\u2003\\u2004\\u2005\\u2006\\u2007\\u2008\\u2009\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000') <> ''");

            migrationBuilder.CreateIndex(
                name: "ux_equipment_categories_code",
                table: "equipment_categories",
                column: "code",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_equipment_categories_code_not_empty",
                table: "equipment_categories",
                sql: "btrim(code, E'\\u0009\\u000A\\u000B\\u000C\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000\\u2001\\u2002\\u2003\\u2004\\u2005\\u2006\\u2007\\u2008\\u2009\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000') <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "ck_equipment_categories_name_not_empty",
                table: "equipment_categories",
                sql: "btrim(name, E'\\u0009\\u000A\\u000B\\u000C\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000\\u2001\\u2002\\u2003\\u2004\\u2005\\u2006\\u2007\\u2008\\u2009\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000') <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_assets_archived_by",
                table: "assets",
                column: "archived_by");

            migrationBuilder.CreateIndex(
                name: "IX_assets_equipment_model_id",
                table: "assets",
                column: "equipment_model_id");

            migrationBuilder.CreateIndex(
                name: "ux_assets_inventory_number",
                table: "assets",
                column: "inventory_number",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_assets_equipment_models_equipment_model_id",
                table: "assets",
                column: "equipment_model_id",
                principalTable: "equipment_models",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_assets_users_archived_by",
                table: "assets",
                column: "archived_by",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_service_requests_assets_customer_id_asset_id",
                table: "service_requests",
                columns: new[] { "customer_id", "asset_id" },
                principalTable: "assets",
                principalColumns: new[] { "customer_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_assets_equipment_models_equipment_model_id",
                table: "assets");

            migrationBuilder.DropForeignKey(
                name: "FK_assets_users_archived_by",
                table: "assets");

            migrationBuilder.DropForeignKey(
                name: "FK_service_requests_assets_customer_id_asset_id",
                table: "service_requests");

            migrationBuilder.DropIndex(
                name: "IX_service_requests_customer_id_asset_id",
                table: "service_requests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_equipment_models_manufacturer_not_empty",
                table: "equipment_models");

            migrationBuilder.DropCheckConstraint(
                name: "ck_equipment_models_model_name_not_empty",
                table: "equipment_models");

            migrationBuilder.DropIndex(
                name: "ux_equipment_categories_code",
                table: "equipment_categories");

            migrationBuilder.DropCheckConstraint(
                name: "ck_equipment_categories_code_not_empty",
                table: "equipment_categories");

            migrationBuilder.DropCheckConstraint(
                name: "ck_equipment_categories_name_not_empty",
                table: "equipment_categories");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_assets_customer_id_id",
                table: "assets");

            migrationBuilder.DropIndex(
                name: "IX_assets_archived_by",
                table: "assets");

            migrationBuilder.DropIndex(
                name: "IX_assets_equipment_model_id",
                table: "assets");

            migrationBuilder.DropIndex(
                name: "ux_assets_inventory_number",
                table: "assets");

            migrationBuilder.DropColumn(
                name: "archive_reason",
                table: "assets");

            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "assets");

            migrationBuilder.DropColumn(
                name: "archived_by",
                table: "assets");

            migrationBuilder.DropColumn(
                name: "inventory_number",
                table: "assets");

            migrationBuilder.CreateIndex(
                name: "IX_service_requests_asset_id",
                table: "service_requests",
                column: "asset_id");

            migrationBuilder.CreateIndex(
                name: "IX_service_requests_customer_id",
                table: "service_requests",
                column: "customer_id");

            migrationBuilder.AddForeignKey(
                name: "FK_service_requests_assets_asset_id",
                table: "service_requests",
                column: "asset_id",
                principalTable: "assets",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
