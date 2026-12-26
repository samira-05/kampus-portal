using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KampusPortal.Migrations
{
    /// <inheritdoc />
    public partial class AddClubManager : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ManagerId",
                table: "Clubs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clubs_ManagerId",
                table: "Clubs",
                column: "ManagerId");

            migrationBuilder.AddForeignKey(
                name: "FK_Clubs_AspNetUsers_ManagerId",
                table: "Clubs",
                column: "ManagerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Clubs_AspNetUsers_ManagerId",
                table: "Clubs");

            migrationBuilder.DropIndex(
                name: "IX_Clubs_ManagerId",
                table: "Clubs");

            migrationBuilder.DropColumn(
                name: "ManagerId",
                table: "Clubs");
        }
    }
}
