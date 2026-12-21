using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceFlow.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ServiceFlowDbContext))]
[Migration("20261213120000_AddPersistedIdentityAndBranches")]
partial class AddPersistedIdentityAndBranches
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        PersistedIdentityModelSnapshotDefinition.Build(modelBuilder);
    }
}
