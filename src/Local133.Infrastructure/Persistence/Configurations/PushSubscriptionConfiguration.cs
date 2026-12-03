using Local133.Domain.Notifications.Push;
using Local133.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Local133.Infrastructure.Persistence.Configurations;

/// <summary>Dispositivos suscritos a las notificaciones push (9.1). Sin filtro de tenant: son del usuario.</summary>
public class PushSubscriptionConfiguration : IEntityTypeConfiguration<PushSubscription>
{
    public void Configure(EntityTypeBuilder<PushSubscription> builder)
    {
        builder.ToTable("PushSubscriptions");

        builder.Property(p => p.UserId).HasMaxLength(450);
        builder.Property(p => p.Endpoint).HasMaxLength(PushSubscription.EndpointMaxLength).IsUnicode(false);
        builder.Property(p => p.P256dh).HasMaxLength(PushSubscription.P256dhLength).IsUnicode(false);
        builder.Property(p => p.Auth).HasMaxLength(PushSubscription.AuthLength).IsUnicode(false);
        builder.Property(p => p.DeviceLabel).HasMaxLength(PushSubscription.DeviceLabelMaxLength);

        // Cascade: un dispositivo no tiene sentido sin su usuario (y no guarda historial de nada).
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // El mismo navegador se reasigna en lugar de duplicarse (otro usuario u otra sesión).
        builder.HasIndex(p => p.Endpoint).IsUnique();
        // Envío y borrado por usuario (y su sesión).
        builder.HasIndex(p => new { p.UserId, p.SessionId });
    }
}
