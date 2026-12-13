using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SukoonDesk.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StaffCnic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Cnic",
                table: "AspNetUsers",
                type: "character varying(13)",
                maxLength: 13,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_Cnic",
                table: "AspNetUsers",
                column: "Cnic",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_Cnic",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "Cnic",
                table: "AspNetUsers");
        }
    }
}
