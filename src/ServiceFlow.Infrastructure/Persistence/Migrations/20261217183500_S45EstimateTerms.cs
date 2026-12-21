using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class S45EstimateTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_estimates_currency_format",
                table: "estimates");

            migrationBuilder.AddColumn<decimal>(
                name: "tax_amount",
                table: "estimates",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "tax_rate",
                table: "estimates",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "total_with_tax",
                table: "estimates",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM estimates WHERE currency NOT IN ('RUB','USD','EUR','CNY','KZT','BYN','UAH','TRY','GBP')) THEN RAISE EXCEPTION 'G9 preflight: estimates with currency outside the allowlist exist; audit data before upgrading.'; END IF; END $$;");

            migrationBuilder.Sql("UPDATE estimates SET tax_amount = round(total * tax_rate / 100, 2), total_with_tax = total + round(total * tax_rate / 100, 2);");

            migrationBuilder.AddCheckConstraint(
                name: "ck_estimates_currency_allowed",
                table: "estimates",
                sql: "currency IN ('RUB','USD','EUR','CNY','KZT','BYN','UAH','TRY','GBP')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_estimates_tax_consistency",
                table: "estimates",
                sql: "tax_rate >= 0 AND tax_amount >= 0 AND total_with_tax >= 0 AND tax_amount = round(total * tax_rate / 100, 2) AND total_with_tax = total + tax_amount");

            migrationBuilder.AddCheckConstraint(
                name: "ck_estimates_tax_rate_range",
                table: "estimates",
                sql: "tax_rate >= 0 AND tax_rate <= 100");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_estimates_currency_allowed",
                table: "estimates");

            migrationBuilder.DropCheckConstraint(
                name: "ck_estimates_tax_consistency",
                table: "estimates");

            migrationBuilder.DropCheckConstraint(
                name: "ck_estimates_tax_rate_range",
                table: "estimates");

            migrationBuilder.DropColumn(
                name: "tax_amount",
                table: "estimates");

            migrationBuilder.DropColumn(
                name: "tax_rate",
                table: "estimates");

            migrationBuilder.DropColumn(
                name: "total_with_tax",
                table: "estimates");

            migrationBuilder.AddCheckConstraint(
                name: "ck_estimates_currency_format",
                table: "estimates",
                sql: "currency ~ '^[A-Z]{3}$'");
        }
    }
}
