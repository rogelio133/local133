using Local133.Domain.Waitlist;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Identity;

/// <summary>Invitación vigente (sin usar, sin revocar y sin vencer) con los datos de su entrada.</summary>
public sealed record UsableInvitation(
    int Id, int WaitlistEntryId, string Email, string Name, string? ReferralCode, DateTimeOffset ExpiresAt);

/// <summary>Busca invitaciones por su token (7.1). Lo usan la liga, Register, ExternalLogin y el alta.</summary>
public class Invitations(AppDbContext db, TimeProvider clock)
{
    public async Task<UsableInvitation?> FindUsableAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (!Invitation.HasTokenShape(token))
        {
            return null;
        }

        var hash = Invitation.HashToken(token!);
        var now = clock.GetUtcNow();
        return await db.Invitations.AsNoTracking()
            .Where(i => i.TokenHash == hash && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
            .Join(db.WaitlistEntries, i => i.WaitlistEntryId, e => e.Id,
                (i, e) => new UsableInvitation(i.Id, e.Id, i.Email, e.Name, e.ReferralCode, i.ExpiresAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>La invitación de la cookie <see cref="InvitationCookie"/>, si sigue vigente.</summary>
    public Task<UsableInvitation?> FromCookieAsync(HttpRequest request, CancellationToken cancellationToken = default) =>
        FindUsableAsync(InvitationCookie.Read(request), cancellationToken);
}
