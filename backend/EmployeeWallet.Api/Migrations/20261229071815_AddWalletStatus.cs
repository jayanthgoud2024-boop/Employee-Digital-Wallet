using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeWallet.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWalletStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "Wallets",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Wallets_Status",
                table: "Wallets",
                sql: "[Status] IN ('Active', 'Frozen')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Wallets_Status",
                table: "Wallets");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Wallets");
        }
    }
}
