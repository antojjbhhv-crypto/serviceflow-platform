using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S22AssetStatusOutOfService : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM assets
                        WHERE status NOT IN ('Active', 'Retired', 'ACTIVE', 'OUT_OF_SERVICE', 'RETIRED')
                    ) THEN
                        RAISE EXCEPTION 'Unknown asset status value; expected Active or Retired before conversion.'
                            USING ERRCODE = '23514';
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql("UPDATE assets SET status = 'ACTIVE' WHERE status = 'Active';");
            migrationBuilder.Sql("UPDATE assets SET status = 'RETIRED' WHERE status = 'Retired';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_assets_status",
                table: "assets",
                sql: "status IN ('ACTIVE','OUT_OF_SERVICE','RETIRED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_assets_status",
                table: "assets");

            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM assets WHERE status = 'OUT_OF_SERVICE') THEN
                        RAISE EXCEPTION 'Cannot downgrade asset status OUT_OF_SERVICE to the previous model.'
                            USING ERRCODE = '23514';
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql("UPDATE assets SET status = 'Active' WHERE status = 'ACTIVE';");
            migrationBuilder.Sql("UPDATE assets SET status = 'Retired' WHERE status = 'RETIRED';");
        }
    }
}
