using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ServiceFlow.Infrastructure.Persistence;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(ServiceFlowDbContext))]
    [Migration("20261217120000_S31BusinessNumberSequences")]
    public partial class S31BusinessNumberSequences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TABLE business_number_sequences (
                    entity_kind text NOT NULL,
                    year integer NOT NULL,
                    last_value bigint NOT NULL,
                    CONSTRAINT pk_business_number_sequences PRIMARY KEY (entity_kind, year),
                    CONSTRAINT ck_business_number_sequences_entity_kind CHECK (entity_kind IN ('SR', 'WO')),
                    CONSTRAINT ck_business_number_sequences_year CHECK (year >= 2000 AND year <= 9999),
                    CONSTRAINT ck_business_number_sequences_last_value CHECK (last_value >= 0)
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS business_number_sequences;");
        }
    }
}
