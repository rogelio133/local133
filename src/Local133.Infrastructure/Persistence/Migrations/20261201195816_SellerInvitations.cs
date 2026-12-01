using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Local133.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SellerInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxAdditionalSellers",
                table: "SystemSettings",
                type: "int",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.CreateTable(
                name: "MerchantInvitations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MerchantId = table.Column<int>(type: "int", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TokenHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    MerchantMemberId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantInvitations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MerchantInvitations_MerchantMembers_MerchantMemberId",
                        column: x => x.MerchantMemberId,
                        principalTable: "MerchantMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MerchantInvitations_Merchants_MerchantId",
                        column: x => x.MerchantId,
                        principalTable: "Merchants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "SystemSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "MaxAdditionalSellers",
                value: 3);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SystemSettings_MaxAdditionalSellers",
                table: "SystemSettings",
                sql: "[MaxAdditionalSellers] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantInvitations_MerchantId_Email_Open",
                table: "MerchantInvitations",
                columns: new[] { "MerchantId", "Email" },
                unique: true,
                filter: "[UsedAt] IS NULL AND [RevokedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantInvitations_MerchantMemberId",
                table: "MerchantInvitations",
                column: "MerchantMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantInvitations_TokenHash",
                table: "MerchantInvitations",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MerchantInvitations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SystemSettings_MaxAdditionalSellers",
                table: "SystemSettings");

            migrationBuilder.DropColumn(
                name: "MaxAdditionalSellers",
                table: "SystemSettings");
        }
    }
}
