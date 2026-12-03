using Local133.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Local133.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// CLABE única (5.2): se detiene con un mensaje claro si hay CLABEs repetidas fuera de <c>Error</c> (hay que
    /// depurarlas antes) y crea el índice único filtrado.
    /// </summary>
    public partial class UniqueClabe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(BankAccountConfiguration.DuplicateClabeGuardSql);

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_Clabe",
                table: "BankAccounts",
                column: "Clabe",
                unique: true,
                filter: "[CodiStatus] <> 'Error'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BankAccounts_Clabe",
                table: "BankAccounts");
        }
    }
}
