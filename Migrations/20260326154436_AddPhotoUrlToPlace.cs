using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Routa.Migrations
{
    /// <inheritdoc />
    public partial class AddPhotoUrlToPlace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PhotoUrl",
                table: "Places",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PhotoUrl",
                table: "Places");
        }
    }
}
