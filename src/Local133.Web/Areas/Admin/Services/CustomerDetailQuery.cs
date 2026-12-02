using Local133.Application.Subscriptions;
using Local133.Domain.BankAccounts;
using Local133.Domain.Common;
using Local133.Domain.Sales;
using Local133.Domain.Settings;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Persistence;
using Local133.Web.Areas.Admin.Models;
using Local133.Web.Areas.Merchant.Models;
using Local133.Web.Areas.Merchant.Services;
using Local133.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Local133.Web.Areas.Admin.Services;

/// <summary>
/// Pestañas del detalle de un cliente en el admin. Solo lectura (las acciones llegan en la 6.2 y la 6.3). Devuelven
/// <c>null</c> si el vendedor no existe. Nunca muestran la CLABE completa ni el celular completo.
/// </summary>
public sealed class CustomerDetailQuery(AppDbContext db, IPlanAccess plans, TimeProvider clock)
{
    public async Task<CustomerGeneralViewModel?> GeneralAsync(int id, CancellationToken cancellationToken)
    {
        var data = await (
            from m in db.Merchants.AsNoTracking()
            join u in db.Users on m.UserId equals u.Id
            where m.Id == id
            select new { Merchant = m, u.Email, u.EmailConfirmed, u.TermsAcceptedAt, u.TermsVersion, u.MarketingEmailsAcceptedAt, UserId = u.Id })
            .SingleOrDefaultAsync(cancellationToken);
        if (data is null)
        {
            return null;
        }

        var header = await HeaderAsync(data.Merchant, data.Email, CustomerTab.General, cancellationToken);
        var logins = await db.UserLogins.AsNoTracking()
            .Where(l => l.UserId == data.UserId)
            .Select(l => l.ProviderDisplayName ?? l.LoginProvider)
            .OrderBy(name => name)
            .ToListAsync(cancellationToken);
        var today = Today;
        var (sellers, invitations) = await SellersAsync(id, today, cancellationToken);
        return new CustomerGeneralViewModel(
            header,
            data.Merchant.OwnerName,
            data.Merchant.BusinessName,
            data.Email ?? string.Empty,
            data.EmailConfirmed,
            logins,
            SaleFormats.DateTime(data.Merchant.CreatedAt, today),
            data.TermsAcceptedAt is { } accepted
                ? $"{SaleFormats.DateTime(accepted, today)}{(data.TermsVersion is { } v ? $" (versión {v})" : null)}"
                : null,
            data.Merchant.ActivationEmailSentAt is { } sent ? SaleFormats.DateTime(sent, today) : null,
            sellers,
            invitations,
            data.MarketingEmailsAcceptedAt is { } marketing ? SaleFormats.DateTime(marketing, today) : null);
    }

    /// <summary>Invitaciones sin aceptar que se listan (las más recientes).</summary>
    private const int SellerInvitationRows = 20;

    /// <summary>
    /// Vendedores adicionales e invitaciones sin aceptar del negocio (8.6). El admin no tiene alcance de tenant: el
    /// <c>MerchantId</c> explícito es la consulta en sí.
    /// </summary>
    private async Task<(IReadOnlyList<CustomerSellerRow> Sellers, IReadOnlyList<CustomerSellerInvitationRow> Invitations)> SellersAsync(
        int merchantId, DateOnly today, CancellationToken cancellationToken)
    {
        var members = await (
            from mm in db.MerchantMembers.AsNoTracking()
            join u in db.Users on mm.UserId equals u.Id
            where mm.MerchantId == merchantId
            orderby mm.CreatedAt
            select new { mm.DisplayName, u.Email, mm.IsActive, mm.CreatedAt, mm.DeactivatedAt })
            .ToListAsync(cancellationToken);
        var invitations = await db.MerchantInvitations.AsNoTracking()
            .Where(i => i.MerchantId == merchantId && i.UsedAt == null)
            .OrderByDescending(i => i.CreatedAt)
            .Take(SellerInvitationRows)
            .ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();

        return (
            members.Select(m => new CustomerSellerRow(
                m.DisplayName, m.Email ?? string.Empty, m.IsActive, SaleFormats.DateTime(m.CreatedAt, today),
                m.IsActive || m.DeactivatedAt is not { } off ? null : SaleFormats.DateTime(off, today))).ToArray(),
            invitations.Select(i => i.RevokedAt is { } revoked
                ? new CustomerSellerInvitationRow(i.DisplayName, i.Email, CustomerSellerInvitationState.Revoked,
                    $"Revocada el {SaleFormats.DateTime(revoked, today)}")
                : i.IsUsable(now)
                    ? new CustomerSellerInvitationRow(i.DisplayName, i.Email, CustomerSellerInvitationState.Pending,
                        $"Vence el {SaleFormats.DateTime(i.ExpiresAt, today)}")
                    : new CustomerSellerInvitationRow(i.DisplayName, i.Email, CustomerSellerInvitationState.Expired,
                        $"Venció el {SaleFormats.DateTime(i.ExpiresAt, today)}")).ToArray());
    }

    public async Task<CustomerAccountViewModel?> AccountAsync(int id, CancellationToken cancellationToken)
    {
        var header = await HeaderAsync(id, CustomerTab.Account, cancellationToken);
        if (header is null)
        {
            return null;
        }

        var account = await db.BankAccounts.AsNoTracking().SingleOrDefaultAsync(b => b.MerchantId == id, cancellationToken);
        var today = Today;
        return new CustomerAccountViewModel(
            header,
            account is null
                ? null
                : new CustomerBankAccountView(
                    account.HolderName,
                    Clabe.Mask(account.Clabe),
                    account.Alias,
                    account.Entity,
                    account.PeyBankAccountId,
                    account.CodiStatus,
                    account.ErrorMessage,
                    SaleFormats.DateTime(account.SubmittedAt, today),
                    SaleFormats.DateTime(account.StatusUpdatedAt, today),
                    account.StatusCheckedAt is { } checkedAt ? SaleFormats.DateTime(checkedAt, today) : null));
    }

    public async Task<CustomerSalesViewModel?> SalesAsync(
        int id, SaleStatusFilter status, int? page, CancellationToken cancellationToken)
    {
        var header = await HeaderAsync(id, CustomerTab.Sales, cancellationToken);
        if (header is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var today = MexicoTime.Today(now);
        var businessName = await db.Merchants.Where(m => m.Id == id).Select(m => m.BusinessName).SingleAsync(cancellationToken);
        var payments = db.Payments.AsNoTracking().Where(p => p.MerchantId == id);
        var (monthStart, monthEnd) = MexicoTime.MonthRange(today);
        var collectedTotal = await payments.SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
        var collectedMonth = await payments.Where(p => p.PaidAt >= monthStart && p.PaidAt < monthEnd)
            .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;

        var all = db.Sales.AsNoTracking().Where(s => s.MerchantId == id);
        var paidSales = await all.CountAsync(s => s.Status == SaleStatus.Paid, cancellationToken);
        var sales = SalesHistoryQuery.WithStatus(all, status, now);
        var pageInfo = PageInfo.For(page, CustomerSalesViewModel.PageSize, await sales.CountAsync(cancellationToken));
        var rows = await sales
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .Skip(pageInfo.Skip).Take(pageInfo.PageSize)
            .Select(s => new { s.Id, s.Folio, s.CreatedAt, s.Concept, s.Amount, s.Status, s.ExpiresAt, s.Method, s.Source, s.PhoneNumber })
            .ToListAsync(cancellationToken);

        // Cobros del mes (concretados y generados), con su propia consulta (5.14: ya no hay límite del gratuito).
        var monthPaid = await all.CountAsync(s => s.PaidAt >= monthStart && s.PaidAt < monthEnd, cancellationToken);
        var monthGenerated = await all.CountAsync(s => s.CreatedAt >= monthStart && s.CreatedAt < monthEnd, cancellationToken);
        return new CustomerSalesViewModel
        {
            Header = header,
            CollectedTotalText = SaleQrViewModel.FormatAmount(collectedTotal),
            CollectedMonthText = SaleQrViewModel.FormatAmount(collectedMonth),
            PaidSalesCount = paidSales,
            MonthPaidCount = monthPaid,
            MonthGeneratedCount = monthGenerated,
            Rows = rows.Select(s => new CustomerSaleRow(
                    s.Id,
                    s.Folio,
                    SaleFormats.DateTime(s.CreatedAt, today),
                    Sale.ConceptTextOf(s.Concept),
                    SaleQrViewModel.FormatAmount(s.Amount),
                    s.Status == SaleStatus.Pending && s.ExpiresAt is { } expiresAt && now >= expiresAt ? SaleStatus.Expired : s.Status,
                    s.Method,
                    s.Source,
                    s.PhoneNumber is null ? null : PhoneNumber.Mask(s.PhoneNumber)))
                .ToList(),
            Page = pageInfo,
            Status = status,
        };
    }

    public const int AuditRows = 20;

    public async Task<CustomerPlanViewModel?> PlanAsync(int id, CancellationToken cancellationToken)
    {
        var header = await HeaderAsync(id, CustomerTab.Plan, cancellationToken);
        if (header is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var today = MexicoTime.Today(now);
        var status = (await plans.GetForMerchantAsync(id, cancellationToken)).Status;
        var subscription = await db.Subscriptions.AsNoTracking().SingleOrDefaultAsync(s => s.MerchantId == id, cancellationToken);
        var settings = await db.SystemSettings.AsNoTracking().SingleAsync(s => s.Id == SystemSettings.SingletonId, cancellationToken);

        var periods = await db.SubscriptionPeriods.AsNoTracking()
            .Where(p => p.MerchantId == id)
            .OrderByDescending(p => p.StartsAt).ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken);

        var charges = await db.SubscriptionCharges.AsNoTracking()
            .Where(c => c.MerchantId == id)
            .Include(c => c.Payments)
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

        var referrals = await db.Referrals.AsNoTracking()
            .Where(r => r.ReferrerMerchantId == id || r.ReferredMerchantId == id)
            .OrderByDescending(r => r.RegisteredAt).ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken);
        var otherIds = referrals.Select(r => r.ReferrerMerchantId == id ? r.ReferredMerchantId : r.ReferrerMerchantId).Distinct().ToList();
        var names = (await (
                from m in db.Merchants.AsNoTracking()
                join u in db.Users on m.UserId equals u.Id
                where otherIds.Contains(m.Id)
                select new { m.Id, m.OwnerName, m.BusinessName, u.Email })
            .ToListAsync(cancellationToken))
            .ToDictionary(m => m.Id, m => CustomerListQuery.NamesOf(m.OwnerName, m.BusinessName, m.Email).Name);
        var rewardPeriods = periods.Where(p => p.ReferralId is not null).ToDictionary(p => p.ReferralId!.Value);
        var windowStart = ReferralRewardPolicy.WindowStart(now);

        var audit = await db.AuditLogs.AsNoTracking()
            .Where(a => a.MerchantId == id)
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Take(AuditRows)
            .ToListAsync(cancellationToken);

        var referredBy = referrals.SingleOrDefault(r => r.ReferredMerchantId == id);
        // Mismo criterio que Subscription.ChainEndPlan: el plan del periodo que termina al último.
        var chainEndPlan = periods.OrderBy(p => p.EndsAt).ThenBy(p => p.CreatedAt).LastOrDefault()?.Plan ?? SubscriptionPlan.Pro;
        return new CustomerPlanViewModel
        {
            Header = header,
            Status = status,
            PlanDateText = AdminLabels.PlanDate(status, today),
            DaysLeft = status.DaysLeft(now),
            TrialStartedText = subscription is null ? null : SaleFormats.DateTime(subscription.TrialStartedAt, today),
            ProUntilText = status.LastActiveDay is { } lastPro ? SaleFormats.Date(lastPro, today) : null,
            GraceUntilText = status.LastGraceDay is { } lastGrace ? SaleFormats.Date(lastGrace, today) : null,
            IsFounder = subscription?.IsFounder ?? false,
            FounderNumber = subscription?.FounderNumber,
            NextPlanText = status.NextPlan is { } next && status.NextPlanLastDay is { } nextLast
                ? $"Después {next.Label()} hasta el {SaleFormats.Date(nextLast, today)}"
                : null,
            LastPlan = subscription?.LastPlan,
            LastPackage = subscription?.LastPackage,
            LockedAnnualPriceText = subscription?.LockedAnnualPrice is { } locked ? SaleQrViewModel.FormatAmount(locked) : null,
            LockedAnnualPlan = subscription?.LockedAnnualPlan,
            ChainEndPlan = chainEndPlan,
            Grant = new GrantDaysInput { Notify = true, Plan = chainEndPlan },
            HasSubscription = subscription is not null,
            Periods = periods.Select(p => new PlanPeriodRow(
                    p.Id,
                    p.Kind,
                    p.Plan,
                    SaleFormats.Date(MexicoTime.DateOf(p.StartsAt), today),
                    SaleFormats.Date(LastDay(p.EndsAt), today),
                    (int)Math.Round((p.EndsAt - p.StartsAt).TotalDays),
                    p.Covers(now),
                    p.StartsAt > now,
                    p.SubscriptionChargeId,
                    p.ReferralId))
                .ToList(),
            Charges = charges.Select(c => new PlanChargeRow(
                    c.Id,
                    SaleFormats.DateTime(c.CreatedAt, today),
                    c.Plan,
                    c.Package,
                    SaleQrViewModel.FormatAmount(c.ListPrice),
                    c.DiscountAmount > 0 ? SaleQrViewModel.FormatAmount(c.DiscountAmount) : null,
                    SaleQrViewModel.FormatAmount(c.Amount),
                    c.Status,
                    c.IsFounderPrice,
                    c.PaidAt is { } paidAt ? SaleFormats.DateTime(paidAt, today) : null,
                    c.CreditedManuallyAt is not null,
                    c.PeyPaymentLinkId,
                    c.FailureReason,
                    c.Payments.OrderBy(p => p.PaidAt).Select(p => new PlanPaymentRow(
                            p.PeyTransactionId,
                            p.PaymentMethod,
                            SaleQrViewModel.FormatAmount(p.Amount),
                            SaleQrViewModel.FormatAmount(p.Base),
                            p.Fee is { } fee ? SaleQrViewModel.FormatAmount(fee) : null,
                            SaleFormats.DateTime(p.PaidAt, today)))
                        .ToList()))
                .ToList(),
            ReferredBy = referredBy is null
                ? null
                : new ReferredByView(
                    referredBy.ReferrerMerchantId,
                    names.GetValueOrDefault(referredBy.ReferrerMerchantId) ?? $"#{referredBy.ReferrerMerchantId}",
                    referredBy.Code,
                    PlanLabels.ReferralState(referredBy, settings.ReferralRewardsPerYear).Text),
            Referrals = referrals.Where(r => r.ReferrerMerchantId == id).Select(r =>
                {
                    var (state, text) = PlanLabels.ReferralState(r, settings.ReferralRewardsPerYear);
                    var period = rewardPeriods.GetValueOrDefault(r.Id);
                    return new ReferralAdminRow(
                        r.Id,
                        r.ReferredMerchantId,
                        names.GetValueOrDefault(r.ReferredMerchantId) ?? $"#{r.ReferredMerchantId}",
                        SaleFormats.Date(MexicoTime.DateOf(r.RegisteredAt), today),
                        r.QualifiedAt is { } qualified ? SaleFormats.Date(MexicoTime.DateOf(qualified), today) : null,
                        state,
                        text,
                        period is null
                            ? null
                            : $"{SaleFormats.Date(MexicoTime.DateOf(period.StartsAt), today)} al {SaleFormats.Date(LastDay(period.EndsAt), today)}",
                        r.CanBeRevoked);
                })
                .ToList(),
            RewardsInWindow = referrals.Count(r => r.ReferrerMerchantId == id && r.RewardedAt >= windowStart && r.RevokedAt == null),
            RewardsPerYear = settings.ReferralRewardsPerYear,
            Audit = audit.Select(a => new AuditRow(
                    SaleFormats.DateTime(a.OccurredAt, today), a.ActorEmail, a.Action, a.Summary, a.Note))
                .ToList(),
        };
    }

    /// <summary>Último día (en México) de un fin excluido.</summary>
    private static DateOnly LastDay(DateTimeOffset end) => MexicoTime.DateOf(end.AddTicks(-1));

    private DateOnly Today => MexicoTime.Today(clock.GetUtcNow());

    private async Task<CustomerHeaderViewModel?> HeaderAsync(int id, CustomerTab tab, CancellationToken cancellationToken)
    {
        var data = await (
            from m in db.Merchants.AsNoTracking()
            join u in db.Users on m.UserId equals u.Id
            where m.Id == id
            select new { Merchant = m, u.Email })
            .SingleOrDefaultAsync(cancellationToken);
        return data is null ? null : await HeaderAsync(data.Merchant, data.Email, tab, cancellationToken);
    }

    private async Task<CustomerHeaderViewModel> HeaderAsync(
        Domain.Merchants.Merchant merchant, string? email, CustomerTab tab, CancellationToken cancellationToken)
    {
        var plan = await plans.GetForMerchantAsync(merchant.Id, cancellationToken);
        var (name, business) = CustomerListQuery.NamesOf(merchant.OwnerName, merchant.BusinessName, email);
        return new CustomerHeaderViewModel(merchant.Id, name, business, email ?? string.Empty, merchant.Status, plan.Tier, tab);
    }
}
