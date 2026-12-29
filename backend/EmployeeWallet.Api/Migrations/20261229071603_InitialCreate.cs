using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace EmployeeWallet.Api.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Username = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PasswordSalt = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                    table.CheckConstraint("CK_Users_Role", "[Role] IN ('Admin', 'Employee')");
                });

            migrationBuilder.CreateTable(
                name: "Transactions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SenderId = table.Column<int>(type: "int", nullable: false),
                    ReceiverId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Transactions", x => x.Id);
                    table.CheckConstraint("CK_Transactions_Amount_Positive", "[Amount] > 0");
                    table.CheckConstraint("CK_Transactions_NoSelfTransfer", "[Type] <> 'Transfer' OR [SenderId] <> [ReceiverId]");
                    table.CheckConstraint("CK_Transactions_Type", "[Type] IN ('Transfer', 'TopUp')");
                    table.ForeignKey(
                        name: "FK_Transactions_Users_ReceiverId",
                        column: x => x.ReceiverId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Transactions_Users_SenderId",
                        column: x => x.SenderId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Wallets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Wallets", x => x.Id);
                    table.CheckConstraint("CK_Wallets_Balance_NonNegative", "[Balance] >= 0");
                    table.ForeignKey(
                        name: "FK_Wallets_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "Id", "FullName", "PasswordHash", "PasswordSalt", "Role", "Username" },
                values: new object[,]
                {
                    { 1, "System Administrator", "tpudI77u5pi9WBbre1e6JBjpkx71XLUBn0y/Fh7dKJU=", "uPAUmrPPlD6HpsuZ91M2Wg==", "Admin", "admin" },
                    { 2, "Alice Johnson", "A/Xnb5NVkWE3UeQnxmsnxhE7FRwb7QzNfa6Y88fMbkU=", "6zrGzd0dEFYBEzqwPWDwNg==", "Employee", "alice" },
                    { 3, "Bob Smith", "HgVotwhEiAUYzkD8l9aN8adgELyb8VHoRX4ucsxo5Ac=", "rXJ+HjCWI6pEiDpznxSThg==", "Employee", "bob" },
                    { 4, "Charlie Brown", "4VNWC29R7VJmcuWu1P2Bi89jFN41T8EEZJv61zz+hU0=", "u+GntFxDuSmeXwZpKJqZFg==", "Employee", "charlie" },
                    { 5, "Diana Prince", "DKp7Udd2y8TqcABzuwyAc5aHIviBl/PNPBJBSd0DTNw=", "u5UWLIIgf45MAlOqo/NgjA==", "Employee", "diana" },
                    { 6, "Ethan Hunt", "J+sdzekNKfuCONWngypnWednb3ea++NV1Ed1wmkynk8=", "bVGL1Es1beq9+eIc8r37rg==", "Employee", "ethan" }
                });

            migrationBuilder.InsertData(
                table: "Wallets",
                columns: new[] { "Id", "Balance", "UserId" },
                values: new object[,]
                {
                    { 1, 0m, 1 },
                    { 2, 10000.00m, 2 },
                    { 3, 10000.00m, 3 },
                    { 4, 10000.00m, 4 },
                    { 5, 10000.00m, 5 },
                    { 6, 10000.00m, 6 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_ReceiverId_CreatedAtUtc",
                table: "Transactions",
                columns: new[] { "ReceiverId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_SenderId_CreatedAtUtc",
                table: "Transactions",
                columns: new[] { "SenderId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_Transactions_SenderId_RequestId",
                table: "Transactions",
                columns: new[] { "SenderId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Users_Username",
                table: "Users",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Wallets_UserId",
                table: "Wallets",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Transactions");

            migrationBuilder.DropTable(
                name: "Wallets");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
