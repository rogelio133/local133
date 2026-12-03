using Local133.Domain.BankAccounts;
using Local133.Domain.Merchants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Local133.Infrastructure.Persistence.Configurations;

public class BankAccountConfiguration : IEntityTypeConfiguration<BankAccount>
{
    /// <summary>Índice único filtrado de la CLABE (5.2).</summary>
    public const string ClabeIndexName = "IX_BankAccounts_Clabe";

    /// <summary>
    /// Guarda de la migración <c>UniqueClabe</c> (5.2): se detiene con un mensaje claro si hay CLABEs repetidas fuera
    /// de <c>Error</c>, en lugar de fallar al crear el índice con un error críptico al arrancar.
    /// </summary>
    public const string DuplicateClabeGuardSql = """
        IF EXISTS (SELECT 1 FROM [BankAccounts] WHERE [CodiStatus] <> N'Error' GROUP BY [Clabe] HAVING COUNT(*) > 1)
            THROW 50000, N'UniqueClabe: hay CLABEs repetidas en BankAccounts (fuera de Error). Depúralas antes de migrar (ver log_plan/fase-5.2-clabe-unica.md).', 1;
        """;

    public void Configure(EntityTypeBuilder<BankAccount> builder)
    {
        builder.ToTable("BankAccounts");

        builder.Property(b => b.HolderName).HasMaxLength(BankAccount.HolderNameMaxLength);
        builder.Property(b => b.Clabe).HasMaxLength(Clabe.Length).IsUnicode(false).IsFixedLength();
        builder.Property(b => b.Alias).HasMaxLength(BankAccount.AliasMaxLength);
        builder.Property(b => b.Entity).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.PeyBankAccountId).HasMaxLength(BankAccount.PeyIdMaxLength).IsUnicode(false);
        builder.Property(b => b.CodiStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.ErrorMessage).HasMaxLength(BankAccount.ErrorMessageMaxLength);

        // Restrict: el historial financiero del vendedor no se borra en cascada.
        builder.HasOne<Merchant>()
            .WithMany()
            .HasForeignKey(b => b.MerchantId)
            .OnDelete(DeleteBehavior.Restrict);

        // Una cuenta por vendedor (el cambio de cuenta con historial llega en la Fase 4). También frena un doble envío.
        builder.HasIndex(b => b.MerchantId).IsUnique();
        // El webhook y el sondeo buscan por el id de Pey.
        builder.HasIndex(b => b.PeyBankAccountId).IsUnique();
        // CLABE única entre vendedores (5.2): una cuenta rechazada (Error) no la aparta; la de un vendedor dado de
        // baja sí. La revisión principal está en BankAccountRegistration; esto frena dos altas simultáneas.
        builder.HasIndex(b => b.Clabe)
            .IsUnique()
            .HasFilter("[CodiStatus] <> 'Error'")
            .HasDatabaseName(ClabeIndexName);
    }
}
