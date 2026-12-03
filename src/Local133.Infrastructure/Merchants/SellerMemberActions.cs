using System.Globalization;
using System.Text.Json;
using Local133.Application.Merchants;
using Local133.Application.Subscriptions;
using Local133.Domain.Audit;
using Local133.Domain.Common;
using Local133.Domain.Merchants;
using Local133.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Local133.Infrastructure.Merchants;

/// <summary>
/// Acciones del dueño sobre sus vendedores adicionales (8.4): desactivar, reactivar y renombrar. Cada una toma el
/// candado del renglón del negocio (<see cref="MerchantRowLock"/>), como las invitaciones, y deja su auditoría.
/// </summary>
internal sealed class SellerMemberActions(
    AppDbContext db,
    IPlanAccess plans,
    TimeProvider clock,
    ILogger<SellerMemberActions> logger) : ISellerMemberActions
{
    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    public async Task<SellerActionResult> DeactivateAsync(
        int merchantId, int memberId, OwnerActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await MerchantRowLock.LockAsync(db, merchantId, cancellationToken) is null
            || await FindAsync(merchantId, memberId, cancellationToken) is not { } member)
        {
            return new SellerActionResult.NotFound();
        }

        if (!member.Deactivate(now))
        {
            return new SellerActionResult.Rejected(SellerMessages.AlreadyInactive);
        }

        db.AuditLogs.Add(AuditLog.Create(
            actor.UserId, actor.Email, AuditAction.SellerDeactivated, merchantId,
            $"Desactivó al vendedor adicional {member.DisplayName}.", note: null,
            JsonSerializer.Serialize(new { memberId = member.Id, displayName = member.DisplayName }), now));
        await db.SaveChangesAsync(cancellationToken);

        // Sesión única (8.1): sin sesión vigente, su cookie se rechaza en la siguiente petición; y ya no puede volver a
        // entrar (AppSignInManager.CanSignInAsync).
        await db.Users
            .Where(u => u.Id == member.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CurrentSessionId, (Guid?)null), cancellationToken);
        // Push (9.1): sus dispositivos dejan de recibir avisos del negocio.
        await db.PushSubscriptions.Where(p => p.UserId == member.UserId).ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Dueño {ActorUserId} desactivó al vendedor adicional {MemberId} del vendedor {MerchantId}",
            actor.UserId, member.Id, merchantId);
        return new SellerActionResult.Done($"Listo: desactivamos a {member.DisplayName}. Ya no puede entrar ni cobrar.");
    }

    public async Task<SellerActionResult> ReactivateAsync(
        int merchantId, int memberId, OwnerActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        // Antes del candado, como al invitar: el plan lee sus propias tablas.
        var plan = await plans.GetForMerchantAsync(merchantId, cancellationToken);
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var merchant = await MerchantRowLock.LockAsync(db, merchantId, cancellationToken);
        if (merchant is null || await FindAsync(merchantId, memberId, cancellationToken) is not { } member)
        {
            return new SellerActionResult.NotFound();
        }

        if (member.IsActive)
        {
            return new SellerActionResult.Rejected(SellerMessages.AlreadyActive);
        }
        if (merchant.IsDisabled)
        {
            return new SellerActionResult.Rejected(SellerMessages.MerchantDisabled);
        }
        if (!plan.Entitlements.AllowsAdditionalSellers)
        {
            return new SellerActionResult.Rejected(SellerMessages.PlanNotIncluded);
        }

        // P5 y P7: activos + pendientes; si se bajó el parámetro, no reactiva hasta quedar dentro.
        var max = await SellerLimit.MaxAsync(db, cancellationToken);
        if (await SellerLimit.UsedAsync(db, merchantId, now, cancellationToken) >= max)
        {
            return new SellerActionResult.Rejected(string.Format(Mexico, SellerMessages.LimitReached, max));
        }

        member.Reactivate();
        db.AuditLogs.Add(AuditLog.Create(
            actor.UserId, actor.Email, AuditAction.SellerReactivated, merchantId,
            $"Reactivó al vendedor adicional {member.DisplayName}.", note: null,
            JsonSerializer.Serialize(new { memberId = member.Id, displayName = member.DisplayName }), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Dueño {ActorUserId} reactivó al vendedor adicional {MemberId} del vendedor {MerchantId}",
            actor.UserId, member.Id, merchantId);
        return new SellerActionResult.Done($"Listo: {member.DisplayName} ya puede entrar y cobrar otra vez.");
    }

    public async Task<SellerActionResult> RenameAsync(
        int merchantId, int memberId, string displayName, OwnerActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!PersonName.IsValid(displayName))
        {
            return new SellerActionResult.Rejected(SellerMessages.InvalidName);
        }

        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var merchant = await MerchantRowLock.LockAsync(db, merchantId, cancellationToken);
        if (merchant is null || await FindAsync(merchantId, memberId, cancellationToken) is not { } member)
        {
            return new SellerActionResult.NotFound();
        }
        if (merchant.IsDisabled)
        {
            return new SellerActionResult.Rejected(SellerMessages.RenameDisabled);
        }

        var previous = member.DisplayName;
        if (!member.Rename(displayName))
        {
            return new SellerActionResult.Done($"{member.DisplayName} ya se llamaba así.");
        }

        db.AuditLogs.Add(AuditLog.Create(
            actor.UserId, actor.Email, AuditAction.SellerRenamed, merchantId,
            $"Cambió el nombre del vendedor adicional {previous} a {member.DisplayName}.", note: null,
            JsonSerializer.Serialize(new { memberId = member.Id, previous, displayName = member.DisplayName }), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new SellerActionResult.Done($"Listo: ahora se llama {member.DisplayName}.");
    }

    /// <summary>Sin filtro de tenant (el dueño ya lo tiene, pero la consulta pide el negocio explícito).</summary>
    private Task<MerchantMember?> FindAsync(int merchantId, int memberId, CancellationToken cancellationToken) =>
        db.MerchantMembers.IgnoreQueryFilters()
            .SingleOrDefaultAsync(m => m.Id == memberId && m.MerchantId == merchantId, cancellationToken);
}
