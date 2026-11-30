using System.Globalization;
using System.Text.Json;
using Local133.Application.Admin;
using Local133.Application.Waitlist;
using Local133.Domain.Audit;
using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Email;
using Local133.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Waitlist;

/// <summary>
/// Acciones del admin sobre la lista de espera (7.1). Cada una toma el candado del renglón de la entrada
/// (<c>UPDLOCK</c>) antes de tocar sus invitaciones, en el mismo orden que el alta de la cuenta
/// (<c>AccountRegistration</c>): así revocar e invitar no se cruzan con un registro que está usando la invitación.
/// </summary>
internal sealed class AdminWaitlistActions(
    AppDbContext db,
    IEmailSender emailSender,
    TimeProvider clock,
    ILogger<AdminWaitlistActions> logger) : IAdminWaitlistActions
{
    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    public async Task<AdminPlanResult> InviteAsync(
        int entryId, string portalBaseUrl, AdminActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(portalBaseUrl);

        // Antes del candado: el alta de la cuenta bloquea su renglón de AspNetUsers y luego la entrada; leer los
        // usuarios con la entrada bloqueada podría cruzarse con ella.
        var email = await db.WaitlistEntries.AsNoTracking()
            .Where(e => e.Id == entryId).Select(e => e.Email).SingleOrDefaultAsync(cancellationToken);
        if (email is null)
        {
            return new AdminPlanResult.NotFound();
        }

        if (await HasAccountAsync(email, cancellationToken))
        {
            return new AdminPlanResult.Rejected($"{email} ya tiene una cuenta en Local133.");
        }

        var now = clock.GetUtcNow();
        string token;
        Invitation invitation;
        WaitlistEntry entry;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var locked = await LockEntryAsync(entryId, cancellationToken);
            if (locked is null)
            {
                return new AdminPlanResult.NotFound();
            }

            entry = locked;
            if (!entry.CanInvite)
            {
                return new AdminPlanResult.Rejected("Esta persona ya creó su cuenta.");
            }

            var revoked = await RevokeOpenAsync(entry.Id, now, cancellationToken);
            (invitation, token) = Invitation.Issue(entry, actor.UserId, now);
            db.Invitations.Add(invitation);
            entry.MarkInvited(now);

            var resent = revoked > 0;
            db.AuditLogs.Add(AuditLog.Create(
                actor.UserId, actor.Email,
                resent ? AuditAction.WaitlistInvitationResent : AuditAction.WaitlistInvited,
                merchantId: null,
                resent ? $"Reenvió la invitación a {entry.Email}." : $"Invitó a {entry.Email}.",
                note: null,
                Details(entry, new { expiresAt = invitation.ExpiresAt, revokedPrevious = revoked }),
                now));

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // Otro admin la invitó al mismo tiempo (índice de una invitación abierta por entrada).
                return new AdminPlanResult.Rejected("Alguien más acaba de invitar a esta persona. Recarga la página.");
            }

            await transaction.CommitAsync(cancellationToken);
        }

        logger.LogInformation("Admin {ActorUserId} invitó a la entrada {WaitlistEntryId} (invitación {InvitationId})",
            actor.UserId, entry.Id, invitation.Id);

        try
        {
            var link = InvitationEmails.LinkFor(portalBaseUrl, token);
            await emailSender.SendEmailAsync(
                entry.Email, InvitationEmails.Subject, InvitationEmails.Body(entry.Name, link, invitation.ExpiresAt, portalBaseUrl));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No salió el correo de la invitación {InvitationId}", invitation.Id);
            return new AdminPlanResult.Rejected(
                $"Se creó la invitación para {entry.Email}, pero no salió el correo. Usa «Reenviar».");
        }

        return new AdminPlanResult.Done($"Listo: invitamos a {entry.Email}. La invitación vence el {Date(invitation.ExpiresAt)}.");
    }

    public async Task<AdminPlanResult> InviteNewAsync(
        string email, string name, string portalBaseUrl, AdminActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var normalized = WaitlistEmail.Normalize(email);

        var existingId = await db.WaitlistEntries.AsNoTracking()
            .Where(e => e.Email == normalized).Select(e => (int?)e.Id).SingleOrDefaultAsync(cancellationToken);
        if (existingId is null)
        {
            if (await HasAccountAsync(normalized, cancellationToken))
            {
                return new AdminPlanResult.Rejected($"{normalized} ya tiene una cuenta en Local133.");
            }

            if (normalized.Length is 0 or > WaitlistEmail.MaxLength || !normalized.Contains('@'))
            {
                return new AdminPlanResult.Rejected("Escribe un correo válido.");
            }

            if (!PersonName.IsValid(name))
            {
                return new AdminPlanResult.Rejected("Escribe el nombre solo con letras y espacios.");
            }

            var created = WaitlistEntry.CreateByAdmin(normalized, name, clock.GetUtcNow());
            db.WaitlistEntries.Add(created);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                existingId = created.Id;
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // Se anotó por el formulario en ese momento: se invita esa entrada.
                db.Entry(created).State = EntityState.Detached;
                existingId = await db.WaitlistEntries.AsNoTracking()
                    .Where(e => e.Email == normalized).Select(e => e.Id).SingleAsync(cancellationToken);
            }
        }

        db.ChangeTracker.Clear();
        return await InviteAsync(existingId.Value, portalBaseUrl, actor, cancellationToken);
    }

    public async Task<AdminPlanResult> RevokeAsync(int entryId, AdminActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var entry = await LockEntryAsync(entryId, cancellationToken);
        if (entry is null)
        {
            return new AdminPlanResult.NotFound();
        }

        if (entry.Status != WaitlistStatus.Invited)
        {
            return new AdminPlanResult.Rejected("Esta persona no tiene una invitación vigente.");
        }

        var revoked = await RevokeOpenAsync(entry.Id, now, cancellationToken);
        entry.ReturnToPending();
        db.AuditLogs.Add(AuditLog.Create(
            actor.UserId, actor.Email, AuditAction.WaitlistInvitationRevoked, merchantId: null,
            $"Revocó la invitación de {entry.Email}.", note: null, Details(entry, new { revoked }), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Admin {ActorUserId} revocó la invitación de la entrada {WaitlistEntryId}", actor.UserId, entry.Id);
        return new AdminPlanResult.Done($"Listo: revocamos la invitación de {entry.Email}. Volvió a la fila.");
    }

    public async Task<AdminPlanResult> DiscardAsync(int entryId, AdminActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var entry = await LockEntryAsync(entryId, cancellationToken);
        if (entry is null)
        {
            return new AdminPlanResult.NotFound();
        }

        if (!entry.CanDiscard)
        {
            return new AdminPlanResult.Rejected(entry.Status == WaitlistStatus.Registered
                ? "Esta persona ya creó su cuenta."
                : "Esta persona ya estaba descartada.");
        }

        var revoked = await RevokeOpenAsync(entry.Id, now, cancellationToken);
        entry.Discard(now);
        db.AuditLogs.Add(AuditLog.Create(
            actor.UserId, actor.Email, AuditAction.WaitlistDiscarded, merchantId: null,
            $"Descartó a {entry.Email} de la lista de espera.", note: null, Details(entry, new { revoked }), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Admin {ActorUserId} descartó la entrada {WaitlistEntryId}", actor.UserId, entry.Id);
        return new AdminPlanResult.Done($"Listo: descartamos a {entry.Email}.");
    }

    /// <summary>Lee la entrada con candado de actualización hasta el fin de la transacción.</summary>
    private Task<WaitlistEntry?> LockEntryAsync(int entryId, CancellationToken cancellationToken) =>
        db.WaitlistEntries
            .FromSqlInterpolated($"SELECT * FROM [WaitlistEntries] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {entryId}")
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Revoca en la base la invitación abierta de la entrada (antes de crear otra: índice único filtrado).</summary>
    private Task<int> RevokeOpenAsync(int entryId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Invitations
            .Where(i => i.WaitlistEntryId == entryId && i.UsedAt == null && i.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now), cancellationToken);

    private Task<bool> HasAccountAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        var upper = normalizedEmail.ToUpperInvariant();
        return db.Users.AnyAsync(u => u.NormalizedEmail == upper, cancellationToken);
    }

    private static string Details(WaitlistEntry entry, object extra) =>
        JsonSerializer.Serialize(new { waitlistEntryId = entry.Id, email = entry.Email, extra });

    private static string Date(DateTimeOffset instant) =>
        MexicoTime.ToLocal(instant).ToString("d 'de' MMMM 'a las' HH:mm", Mexico);
}
