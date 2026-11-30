using System.Net;
using Local133.Domain.Common;
using Local133.Domain.Pey;
using Local133.Domain.Merchants;
using Local133.Domain.Subscriptions;
using Local133.Infrastructure.Email;
using Local133.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Local133.IntegrationTests.Subscriptions;

/// <summary>
/// Ajustes 2026-11-30: quien se acaba de registrar (sin suscripción: su prueba empieza con el primer cobro) puede pagar
/// su plan. El cargo queda pagado sin periodo y, al primer cobro, la prueba empieza como siempre y lo pagado se encadena
/// al terminarla. Solo un pedido mientras espera.
/// </summary>
public class OnboardingPaymentTests(Local133WebFactory factory) : SubscriptionPaymentTestBase(factory)
{
    [Fact]
    public async Task Recien_registrado_ve_Adquirir_plan_los_paquetes_y_el_pedido_empieza_al_terminar_la_prueba()
    {
        var client = await ActiveMerchantAsync(Email, PeyCodiStatus.Processing, MerchantStatus.BankAccountInReview);

        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));
        var choose = WebUtility.HtmlDecode(await GetHtmlAsync(client, CheckoutUrl));
        var summary = WebUtility.HtmlDecode(await GetHtmlAsync(client, SummaryUrl(SubscriptionPlan.Pro, SubscriptionPackage.OneMonth)));

        Assert.Contains("data-plan-onboarding", plan);
        Assert.Contains("data-plan-action=\"acquire\"", plan);
        Assert.Contains("ya puedes elegir tu plan: empieza cuando termine tu prueba", plan);
        Assert.Contains("data-plan-offer", choose);
        Assert.DoesNotContain("data-checkout-not-allowed", choose);
        Assert.Contains("Empieza al terminar tu prueba", choose);
        Assert.Contains("Tu prueba de Pro sigue empezando con tu primer cobro", choose);
        Assert.Contains("data-checkout-form", summary);
        Assert.Contains("Tu Pro empieza cuando termine tu prueba de Pro, que arranca con tu primer cobro", summary);
        Assert.DoesNotContain("data-order-period", summary);
        Assert.Empty(Factory.Gateway.PaymentLinkRequests);
    }

    [Fact]
    public async Task El_pago_queda_esperando_la_prueba_y_no_deja_pagar_otra_vez()
    {
        var client = await ActiveMerchantAsync(Email);
        var charge = await CreateChargeAsync(client);

        var status = await WebhookStatusAsync(await PostWebhookAsync(LinkWebhookBody(charge, "paid", (NewTransactionId(), charge.Amount))));

        Assert.Equal("Processed", status);
        Assert.Equal(SubscriptionChargeStatus.Paid, (await LoadChargeAsync(charge.Id)).Status);
        Assert.Null(await SubscriptionOfAsync(charge.MerchantId));
        Assert.False(await WithDbAsync(db => db.SubscriptionPeriods.IgnoreQueryFilters().AnyAsync(p => p.SubscriptionChargeId == charge.Id)));

        var email = Factory.Emails.Last(Email);
        Assert.Equal(MerchantEmails.SubscriptionPaidSubject, email.Subject);
        Assert.Contains(MerchantEmails.AwaitingTrialText("Pro"), WebUtility.HtmlDecode(email.Html));

        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));
        Assert.Contains("data-plan-awaiting-trial", plan);
        Assert.Contains("Ya pagaste Pro (1 mes).", plan);
        Assert.DoesNotContain("data-plan-actions", plan);
        Assert.Contains("data-plan-order", plan);

        var receipt = WebUtility.HtmlDecode(await GetHtmlAsync(client, $"/app/plan/pedidos/{charge.Id}/comprobante"));
        Assert.Contains("Empieza cuando termine tu prueba, que arranca con tu primer cobro", receipt);

        // Un solo pedido mientras espera: ni paquetes ni cargo nuevo.
        var summary = WebUtility.HtmlDecode(await GetHtmlAsync(client, SummaryUrl(SubscriptionPlan.Basic, SubscriptionPackage.OneMonth)));
        Assert.Contains("data-checkout-not-allowed", summary);
        Assert.Contains("Ya pagaste tu plan", summary);
        Assert.DoesNotContain("data-checkout-form", summary);
        var again = await PayAsync(client, SubscriptionPackage.OneMonth, SubscriptionPlan.Basic, expectedTotal: "99.00");
        Assert.Equal(SummaryUrl(SubscriptionPlan.Basic, SubscriptionPackage.OneMonth), Location(again));
        Assert.Single(await ChargesAsync());
    }

    [Theory]
    [InlineData(SubscriptionPlan.Pro, PlanTier.Pro)]
    [InlineData(SubscriptionPlan.Basic, PlanTier.Trial)]
    public async Task El_primer_cobro_empieza_la_prueba_y_lo_pagado_va_despues(SubscriptionPlan paidPlan, PlanTier tierDuringTrial)
    {
        var client = await ActiveMerchantAsync(Email);
        var charge = await CreateChargeAsync(client, SubscriptionPackage.OneMonth, paidPlan);
        await PostWebhookAsync(LinkWebhookBody(charge, "paid", (NewTransactionId(), charge.Amount)));

        var sale = await ChargeAsync(client);
        var paidAt = DateTimeOffset.UtcNow.AddMinutes(-3);
        Assert.Equal("Processed", await WebhookStatusAsync(await PostWebhookAsync(QrPaymentBodyFor(sale, paidAt: paidAt))));

        var subscription = await LoadSubscriptionAsync(Email);
        var trial = Assert.Single(subscription.Periods, p => p.Kind == SubscriptionPeriodKind.Trial);
        Assert.Equal(paidAt.ToUnixTimeSeconds(), trial.StartsAt.ToUnixTimeSeconds()); // la prueba sigue empezando con el cobro
        var paid = Assert.Single(subscription.Periods, p => p.Kind == SubscriptionPeriodKind.Paid);
        Assert.Equal(charge.Id, paid.SubscriptionChargeId);
        Assert.Equal(paidPlan, paid.Plan);
        Assert.Equal(trial.EndsAt, paid.StartsAt);
        Assert.Equal(MexicoTime.AddMonths(trial.EndsAt, 1), paid.EndsAt);
        Assert.Equal(paid.EndsAt, subscription.ProUntil);
        Assert.Equal(paidPlan, subscription.LastPlan);
        Assert.True(subscription.IsFounder); // se cotizó como fundador: el número se asigna al encadenarlo
        Assert.Equal(1, subscription.FounderNumber);

        var plan = WebUtility.HtmlDecode(await GetHtmlAsync(client, PlanUrl));
        Assert.Contains($"data-plan-tier=\"{tierDuringTrial}\"", plan);
        Assert.DoesNotContain("data-plan-awaiting-trial", plan);
        var receipt = WebUtility.HtmlDecode(await GetHtmlAsync(client, $"/app/plan/pedidos/{charge.Id}/comprobante"));
        Assert.DoesNotContain("Empieza cuando termine tu prueba", receipt);
    }
}
