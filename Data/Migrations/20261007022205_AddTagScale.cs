using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MetalCoreHMIOverview.Data.Migrations
{

    public partial class AddTagScale : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "Scale",
                table: "TagDefinitions",
                type: "float",
                nullable: false,
                defaultValue: 1.0);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Scale",
                table: "TagDefinitions");
        }
    }
}
