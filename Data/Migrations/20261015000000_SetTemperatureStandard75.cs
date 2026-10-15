using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MetalCoreHMIOverview.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261015000000_SetTemperatureStandard75")]
    public partial class SetTemperatureStandard75 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE TagDefinitions SET Standard = 75 WHERE Section = 'Temperature' AND Metric = 2 AND Standard = 70");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE TagDefinitions SET Standard = 70 WHERE Section = 'Temperature' AND Metric = 2 AND Standard = 75");
        }
    }
}
