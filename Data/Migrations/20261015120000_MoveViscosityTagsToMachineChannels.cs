using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MetalCoreHMIOverview.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261015120000_MoveViscosityTagsToMachineChannels")]
    public partial class MoveViscosityTagsToMachineChannels : Migration
    {
        private const int MachineCount = 8;

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            for (var machineNo = 1; machineNo <= MachineCount; machineNo++)
            {
                migrationBuilder.Sql($"UPDATE TagDefinitions SET NodeId = REPLACE(NodeId, 'Metalcore.viscosity#{machineNo}-', 'Metalcore#{machineNo}.viscosity#{machineNo}-') WHERE NodeId LIKE 'ns=2;s=Metalcore.viscosity#{machineNo}-%'");
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            for (var machineNo = 1; machineNo <= MachineCount; machineNo++)
            {
                migrationBuilder.Sql($"UPDATE TagDefinitions SET NodeId = REPLACE(NodeId, 'Metalcore#{machineNo}.viscosity#{machineNo}-', 'Metalcore.viscosity#{machineNo}-') WHERE NodeId LIKE 'ns=2;s=Metalcore#{machineNo}.viscosity#{machineNo}-%'");
            }
        }
    }
}
