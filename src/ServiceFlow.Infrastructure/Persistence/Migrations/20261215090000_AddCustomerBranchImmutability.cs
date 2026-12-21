using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ServiceFlow.Infrastructure.Persistence;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(ServiceFlowDbContext))]
    [Migration("20261215090000_AddCustomerBranchImmutability")]
    public partial class AddCustomerBranchImmutability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE FUNCTION prevent_customers_branch_id_change()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF NEW.branch_id IS DISTINCT FROM OLD.branch_id THEN
                        RAISE EXCEPTION 'customers.branch_id is immutable in G5 v1'
                            USING ERRCODE = '55000';
                    END IF;
                    RETURN NEW;
                END;
                $$;
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER trg_customers_branch_id_immutable
                BEFORE UPDATE OF branch_id ON customers
                FOR EACH ROW
                EXECUTE FUNCTION prevent_customers_branch_id_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_customers_branch_id_immutable ON customers;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS prevent_customers_branch_id_change();");
        }
    }
}
