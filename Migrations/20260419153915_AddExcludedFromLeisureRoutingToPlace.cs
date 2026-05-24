using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Routa.Migrations
{
    /// <inheritdoc />
    public partial class AddExcludedFromLeisureRoutingToPlace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ExcludedFromLeisureRouting",
                table: "Places",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExcludedFromLeisureRouting",
                table: "Places");
        }
    }
}
