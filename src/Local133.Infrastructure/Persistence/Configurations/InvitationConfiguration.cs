using Local133.Domain.Waitlist;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Local133.Infrastructure.Persistence.Configurations;

/// <summary>Invitaciones de la lista de espera (7.1). Sin filtro multi-tenant.</summary>
public class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("Invitations");

        builder.Property(i => i.Email).HasMaxLength(WaitlistEmail.MaxLength);
        builder.Property(i => i.TokenHash).HasMaxLength(Invitation.TokenHashLength).IsUnicode(false).IsFixedLength();
        builder.Property(i => i.CreatedByUserId).HasMaxLength(450);

        // La liga se busca por el hash del token.
        builder.HasIndex(i => i.TokenHash).IsUnique();

        // Una sola invitación abierta (sin usar ni revocar) por entrada: reenviar revoca la anterior primero, y dos
        // admins que invitan a la vez no dejan dos ligas vivas.
        builder.HasIndex(i => i.WaitlistEntryId)
            .IsUnique()
            .HasFilter("[UsedAt] IS NULL AND [RevokedAt] IS NULL")
            .HasDatabaseName("IX_Invitations_WaitlistEntryId_Open");

        builder.HasOne<WaitlistEntry>().WithMany().HasForeignKey(i => i.WaitlistEntryId).OnDelete(DeleteBehavior.Cascade);
    }
}
