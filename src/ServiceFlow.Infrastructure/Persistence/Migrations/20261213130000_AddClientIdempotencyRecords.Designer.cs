using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ServiceFlowDbContext))]
[Migration("20261213130000_AddClientIdempotencyRecords")]
partial class AddClientIdempotencyRecords
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        G5ModelSnapshotDefinition.Build(modelBuilder);
    }
}
