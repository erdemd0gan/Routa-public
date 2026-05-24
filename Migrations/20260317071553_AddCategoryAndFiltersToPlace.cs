using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Routa.Migrations
{
    /// <inheritdoc />
    public partial class AddCategoryAndFiltersToPlace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Places",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "HasLiveMusic",
                table: "Places",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasOutdoorSeating",
                table: "Places",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsReservable",
                table: "Places",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PriceLevel",
                table: "Places",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "HasLiveMusic",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "HasOutdoorSeating",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "IsReservable",
                table: "Places");

            migrationBuilder.DropColumn(
                name: "PriceLevel",
                table: "Places");
        }
    }
}
