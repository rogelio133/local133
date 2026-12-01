using System.Globalization;
using System.Text.Json;
using Local133.Application.Merchants;
using Local133.Application.Subscriptions;
using Local133.Domain.Audit;
using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Domain.Settings;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Merchants;

/// <summary>
/// Invitaciones a vendedores adicionales (8.3). Cada acción toma el candado del renglón del negocio (<c>UPDLOCK</c>)
/// antes de contar e insertar, en el mismo orden que el alta (<c>AccountRegistration.CreateSellerAsync</c>): así dos
/// invitaciones o dos altas a la vez no rebasan el límite.
/// </summary>
internal sealed class SellerInvitationActions(
    AppDbContext db,
    IPlanAccess plans,
    IEmailSender emailSender,
    TimeProvider clock,
    ILogger<SellerInvitationActions> logger) : ISellerInvitationActions
{
    public const string PlanNotIncluded = "Tu plan no incluye vendedores adicionales. Están en Pro.";
    public const string EmailTaken = "{0} ya tiene una cuenta en Local133. Usa otro correo.";
    public const string LimitReached = "Ya tienes el máximo de {0} vendedores adicionales (contando las invitaciones pendientes).";

    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    public async Task<SellerInvitationResult> InviteAsync(
        int merchantId, string email, string displayName, string portalBaseUrl, OwnerActor actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(portalBaseUrl);

        var normalized = WaitlistEmail.Normalize(email);
        if (!MerchantInvitation.IsValidEmail(normalized))
        {
            return new SellerInvitationResult.Rejected("Escribe un correo válido.");
        }
        if (!PersonName.IsValid(displayName))
        {
            return new SellerInvitationResult.Rejected("Escribe el nombre solo con letras y espacios.");
        }

        // Antes del candado (como en 7.1): el alta bloquea su renglón de AspNetUsers y luego el del negocio; leer los
        // usuarios con el negocio bloqueado podría cruzarse con ella.
        if (await HasAccountAsync(normalized, cancellationToken))
        {
            return new SellerInvitationResult.Rejected(string.Format(Mexico, EmailTaken, normalized));
        }

        var plan = await plans.GetForMerchantAsync(merchantId, cancellationToken);
        if (!plan.Entitlements.AllowsAdditionalSellers)
        {
            return new SellerInvitationResult.Rejected(PlanNotIncluded);
        }

        var now = clock.GetUtcNow();
        MerchantInvitation invitation;
        string token;
        string businessLabel;
        bool resent;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var merchant = await LockMerchantAsync(merchantId, cancellationToken);
            if (merchant is null)
            {
                return new SellerInvitationResult.NotFound();
            }

            businessLabel = SellerInvitationEmails.BusinessLabel(merchant.BusinessName, merchant.OwnerName);

            // Reenviar (P1): la abierta del mismo correo se revoca antes de crear otra (índice único filtrado).
            var revoked = await db.MerchantInvitations.IgnoreQueryFilters()
                .Where(i => i.MerchantId == merchantId && i.Email == normalized && i.UsedAt == null && i.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now), cancellationToken);
            resent = revoked > 0;

            var max = await MaxAdditionalSellersAsync(cancellationToken);
            var active = await db.MerchantMembers.IgnoreQueryFilters()
                .CountAsync(m => m.MerchantId == merchantId && m.IsActive, cancellationToken);
            var pending = await db.MerchantInvitations.IgnoreQueryFilters()
                .CountAsync(i => i.MerchantId == merchantId && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now,
                    cancellationToken);
            if (active + pending >= max)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new SellerInvitationResult.Rejected(string.Format(Mexico, LimitReached, max));
            }

            (invitation, token) = MerchantInvitation.Issue(merchantId, normalized, displayName, actor.UserId, now);
            db.MerchantInvitations.Add(invitation);
            db.AuditLogs.Add(AuditLog.Create(
                actor.UserId, actor.Email,
                resent ? AuditAction.SellerInvitationResent : AuditAction.SellerInvited,
                merchantId,
                resent ? $"Reenvió la invitación de vendedor adicional a {normalized}." : $"Invitó a {normalized} como vendedor adicional.",
                note: null,
                JsonSerializer.Serialize(new { email = normalized, displayName = invitation.DisplayName, expiresAt = invitation.ExpiresAt, revokedPrevious = revoked }),
                now));

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                return new SellerInvitationResult.Rejected("Alguien más acaba de invitar a ese correo. Recarga la página.");
            }

            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Dueño {ActorUserId} invitó a un vendedor adicional del vendedor {MerchantId} (invitación {InvitationId})",
            actor.UserId, merchantId, invitation.Id);

        var link = SellerInvitationEmails.LinkFor(portalBaseUrl, token);
        try
        {
            await emailSender.SendEmailAsync(
                invitation.Email,
                SellerInvitationEmails.SubjectFor(businessLabel),
                SellerInvitationEmails.Body(businessLabel, invitation.DisplayName, link, invitation.ExpiresAt, portalBaseUrl));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No salió el correo de la invitación de vendedor adicional {InvitationId}", invitation.Id);
            return new SellerInvitationResult.Rejected(
                $"Se creó la invitación para {invitation.Email}, pero no salió el correo. Copia la liga o usa «Reenviar».", link);
        }

        return new SellerInvitationResult.Done(
            $"Listo: invitamos a {invitation.Email}. La invitación vence el {Date(invitation.ExpiresAt)}.", link);
    }

    public async Task<SellerInvitationResult> RevokeAsync(
        int merchantId, int invitationId, OwnerActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await LockMerchantAsync(merchantId, cancellationToken) is null)
        {
            return new SellerInvitationResult.NotFound();
        }

        var invitation = await db.MerchantInvitations.IgnoreQueryFilters()
            .SingleOrDefaultAsync(i => i.Id == invitationId && i.MerchantId == merchantId, cancellationToken);
        if (invitation is null)
        {
            return new SellerInvitationResult.NotFound();
        }

        if (!invitation.Revoke(now))
        {
            return new SellerInvitationResult.Rejected("Esa invitación ya se usó o ya estaba revocada.");
        }

        db.AuditLogs.Add(AuditLog.Create(
            actor.UserId, actor.Email, AuditAction.SellerInvitationRevoked, merchantId,
            $"Revocó la invitación de vendedor adicional de {invitation.Email}.", note: null,
            JsonSerializer.Serialize(new { invitationId = invitation.Id, email = invitation.Email }), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Dueño {ActorUserId} revocó la invitación {InvitationId} del vendedor {MerchantId}",
            actor.UserId, invitation.Id, merchantId);
        return new SellerInvitationResult.Done($"Listo: revocamos la invitación de {invitation.Email}.");
    }

    private Task<LockedMerchant?> LockMerchantAsync(int merchantId, CancellationToken cancellationToken) =>
        MerchantRowLock.LockAsync(db, merchantId, cancellationToken);

    private Task<int> MaxAdditionalSellersAsync(CancellationToken cancellationToken) =>
        db.SystemSettings.AsNoTracking()
            .Where(s => s.Id == SystemSettings.SingletonId)
            .Select(s => s.MaxAdditionalSellers)
            .SingleAsync(cancellationToken);

    private Task<bool> HasAccountAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        var upper = normalizedEmail.ToUpperInvariant();
        return db.Users.AnyAsync(u => u.NormalizedEmail == upper, cancellationToken);
    }

    private static string Date(DateTimeOffset instant) =>
        MexicoTime.ToLocal(instant).ToString("d 'de' MMMM 'a las' HH:mm", Mexico);
}
