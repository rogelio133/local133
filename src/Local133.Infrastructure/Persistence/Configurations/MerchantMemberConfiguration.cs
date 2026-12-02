using Local133.Domain.Merchants;
using Local133.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Local133.Infrastructure.Persistence.Configurations;

/// <summary>Vendedores adicionales (8.2). Lleva el filtro de tenant (ver <see cref="AppDbContext"/>).</summary>
public class MerchantMemberConfiguration : IEntityTypeConfiguration<MerchantMember>
{
    public void Configure(EntityTypeBuilder<MerchantMember> builder)
    {
        builder.ToTable("MerchantMembers");

        builder.Property(m => m.UserId).HasMaxLength(450);
        builder.Property(m => m.DisplayName).HasMaxLength(PersonName.MaxLength);
        builder.Property(m => m.InvitedByUserId).HasMaxLength(450);

        // Restrict: ni borrar el negocio ni el usuario se lleva en cascada el historial de quién cobró.
        builder.HasOne<Merchant>()
            .WithMany()
            .HasForeignKey(m => m.MerchantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<MerchantMember>(m => m.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Un usuario pertenece a un solo negocio (como dueño o como vendedor adicional).
        builder.HasIndex(m => m.UserId).IsUnique();
        // Lista del dueño y conteo contra el límite del plan.
        builder.HasIndex(m => new { m.MerchantId, m.IsActive });
    }
}
