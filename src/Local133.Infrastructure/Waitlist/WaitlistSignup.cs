using Local133.Application.Admin.Alerts;
using Local133.Application.Waitlist;
using Local133.Domain.Waitlist;
using Local133.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Waitlist;

/// <summary>
/// Alta en la lista de espera (7.1). No revela qué correos existen (D6). Un alta nueva avisa a los admins (A8, 9.6).
/// </summary>
internal sealed class WaitlistSignup(
    AppDbContext db,
    TimeProvider clock,
    IAdminOperationAlerts adminAlerts,
    ILogger<WaitlistSignup> logger) : IWaitlistSignup
{
    public async Task JoinAsync(WaitlistSignupInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var email = WaitlistEmail.Normalize(input.Email);
        var normalizedForIdentity = email.ToUpperInvariant();

        if (await db.WaitlistEntries.AnyAsync(e => e.Email == email, cancellationToken)
            || await db.Users.AnyAsync(u => u.NormalizedEmail == normalizedForIdentity, cancellationToken))
        {
            logger.LogInformation("Alta repetida en la lista de espera: no se guardó nada");
            return;
        }

        var entry = WaitlistEntry.Create(
            email, input.Name, input.BusinessType, input.ReferralCode, input.PrivacyNoticeVersion, clock.GetUtcNow());
        db.WaitlistEntries.Add(entry);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Nueva entrada {WaitlistEntryId} en la lista de espera", entry.Id);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Dos altas simultáneas del mismo correo: la otra ya lo guardó.
            db.Entry(entry).State = EntityState.Detached;
            logger.LogInformation("Alta simultánea en la lista de espera: no se duplicó");
            return;
        }

        // Nunca lanza: el aviso no puede romper el formulario público.
        await adminAlerts.WaitlistJoinedAsync(entry.Id, CancellationToken.None);
    }
}
