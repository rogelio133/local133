using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Local133.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdditionalSellersModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SellerMemberId",
                table: "Sales",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellerName",
                table: "Sales",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MerchantMembers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MerchantId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DeactivatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    InvitedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MerchantMembers_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MerchantMembers_Merchants_MerchantId",
                        column: x => x.MerchantId,
                        principalTable: "Merchants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "AspNetRoles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[] { "6b0c3f0e-4f7e-4a5b-9a51-0d1f6f3e2a03", "b3f6a9d2-1c11-4a1e-8d0a-seller000001", "Seller", "SELLER" });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_SellerMemberId",
                table: "Sales",
                column: "SellerMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantMembers_MerchantId_IsActive",
                table: "MerchantMembers",
                columns: new[] { "MerchantId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantMembers_UserId",
                table: "MerchantMembers",
                column: "UserId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Sales_MerchantMembers_SellerMemberId",
                table: "Sales",
                column: "SellerMemberId",
                principalTable: "MerchantMembers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sales_MerchantMembers_SellerMemberId",
                table: "Sales");

            migrationBuilder.DropTable(
                name: "MerchantMembers");

            migrationBuilder.DropIndex(
                name: "IX_Sales_SellerMemberId",
                table: "Sales");

            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: "6b0c3f0e-4f7e-4a5b-9a51-0d1f6f3e2a03");

            migrationBuilder.DropColumn(
                name: "SellerMemberId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "SellerName",
                table: "Sales");
        }
    }
}
