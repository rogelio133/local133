using Local133.Domain.Legal;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Local133.Infrastructure.Persistence.Configurations;

/// <summary>Lista de espera (7.1). Sin filtro multi-tenant: solo la lee el admin.</summary>
public class WaitlistEntryConfiguration : IEntityTypeConfiguration<WaitlistEntry>
{
    public void Configure(EntityTypeBuilder<WaitlistEntry> builder)
    {
        builder.ToTable("WaitlistEntries");

        builder.Property(e => e.Email).HasMaxLength(WaitlistEmail.MaxLength);
        builder.Property(e => e.Name).HasMaxLength(PersonName.MaxLength);
        builder.Property(e => e.BusinessType).HasMaxLength(WaitlistEntry.BusinessTypeMaxLength);
        builder.Property(e => e.ReferralCode).HasMaxLength(ReferralCode.Length).IsUnicode(false);
        builder.Property(e => e.PrivacyNoticeVersion).HasMaxLength(LegalDocuments.VersionMaxLength);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);

        // Un correo solo se anota una vez (D6).
        builder.HasIndex(e => e.Email).IsUnique();
        // Pantalla del admin: por estatus, la más antigua primero.
        builder.HasIndex(e => new { e.Status, e.CreatedAt });

        // Restrict: la entrada no se borra con el vendedor.
        builder.HasOne<Merchant>().WithMany().HasForeignKey(e => e.MerchantId).OnDelete(DeleteBehavior.Restrict);
    }
}
