namespace Local133.Application.BankAccounts;

/// <summary>
/// Avisa al vendedor que su cuenta bancaria quedó activa y ya puede cobrar. Se llama después de guardar la
/// transición del vendedor a <c>Active</c> (alta, webhook <c>bank.account.updated</c>, sondeo o "Verificar estatus").
/// <para>
/// Es idempotente (un solo aviso por vendedor, aunque dos caminos vean la activación a la vez) y nunca lanza: el
/// aviso no debe tumbar el webhook ni el job, que ya guardaron el cambio.
/// </para>
/// </summary>
public interface IBankAccountActivationNotifier
{
    Task NotifyActivatedAsync(int merchantId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Avisos de la cuenta bancaria en el sitio y por push (9.4), aparte del correo de activación de
/// <see cref="IBankAccountActivationNotifier"/>: <b>activa</b> (M3) y <b>con error</b> (M4, con correo, y la alerta A9 al
/// admin). Se llaman después de guardar la transición de la cuenta. Idempotentes por la llave del aviso (por id de la
/// cuenta en Pey, que cambia al reenviar la CLABE) y nunca lanzan.
/// </summary>
public interface IBankAccountNotices
{
    /// <summary>La cuenta pasó a <c>ACTIVE</c> (alta, webhook, sondeo o «Verificar estatus»).</summary>
    Task ActivatedAsync(int bankAccountId, CancellationToken cancellationToken = default);

    /// <summary>La cuenta pasó a <c>ERROR</c> (webhook, sondeo o «Verificar estatus»).</summary>
    Task FailedAsync(int bankAccountId, CancellationToken cancellationToken = default);
}
