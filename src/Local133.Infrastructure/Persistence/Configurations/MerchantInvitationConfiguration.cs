using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Local133.Infrastructure.Persistence.Configurations;

/// <summary>Invitaciones a vendedores adicionales (8.3). Lleva el filtro de tenant (ver <see cref="AppDbContext"/>).</summary>
public class MerchantInvitationConfiguration : IEntityTypeConfiguration<MerchantInvitation>
{
    public void Configure(EntityTypeBuilder<MerchantInvitation> builder)
    {
        builder.ToTable("MerchantInvitations");

        builder.Property(i => i.Email).HasMaxLength(WaitlistEmail.MaxLength);
        builder.Property(i => i.DisplayName).HasMaxLength(PersonName.MaxLength);
        builder.Property(i => i.TokenHash).HasMaxLength(InvitationToken.HashLength).IsUnicode(false).IsFixedLength();
        builder.Property(i => i.CreatedByUserId).HasMaxLength(450);

        // La liga se busca por el hash del token.
        builder.HasIndex(i => i.TokenHash).IsUnique();

        // Una sola invitación abierta (sin usar ni revocar) por correo en cada negocio: reenviar revoca la anterior
        // primero (P1). También sirve para la lista del dueño.
        builder.HasIndex(i => new { i.MerchantId, i.Email })
            .IsUnique()
            .HasFilter("[UsedAt] IS NULL AND [RevokedAt] IS NULL")
            .HasDatabaseName("IX_MerchantInvitations_MerchantId_Email_Open");

        builder.HasOne<Merchant>().WithMany().HasForeignKey(i => i.MerchantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MerchantMember>().WithMany().HasForeignKey(i => i.MerchantMemberId).OnDelete(DeleteBehavior.Restrict);
    }
}
