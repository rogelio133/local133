using Local133.Domain.Alerts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Local133.Infrastructure.Persistence.Configurations;

public class AdminAlertConfiguration : IEntityTypeConfiguration<AdminAlert>
{
    public void Configure(EntityTypeBuilder<AdminAlert> builder)
    {
        builder.ToTable("AdminAlerts");

        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(40);
        builder.Property(a => a.Severity).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.DedupKey).HasMaxLength(AdminAlert.DedupKeyMaxLength);
        builder.Property(a => a.Title).HasMaxLength(AdminAlert.TitleMaxLength);
        builder.Property(a => a.Body).HasMaxLength(AdminAlert.BodyMaxLength);
        builder.Property(a => a.Url).HasMaxLength(AdminAlert.UrlMaxLength);
        builder.Property(a => a.ResolvedByUserId).HasMaxLength(450);

        // P6: a lo más una por tipo cada hora (la llave lleva el bloque de la hora).
        builder.HasIndex(a => a.DedupKey).IsUnique();
        // /admin/alertas: pendientes o resueltas, la más reciente primero.
        builder.HasIndex(a => new { a.ResolvedAt, a.CreatedAt });
    }
}
