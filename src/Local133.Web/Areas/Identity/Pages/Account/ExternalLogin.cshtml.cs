// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using Local133.Domain.Merchants;
using Local133.Domain.Waitlist;
using Local133.Web.Controllers;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Local133.Web.Hosting;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Local133.Web.Areas.Identity.Pages.Account;

/// <summary>
/// Login y alta con Google. Reglas: si se conserva el correo que manda el proveedor, se da por
/// confirmado; si ya existe una cuenta con ese correo no se liga sola (se entra con contraseña y se liga
/// desde Manage/ExternalLogins).
/// </summary>
[AllowAnonymous]
[SignedInAntiforgeryRedirect]
public class ExternalLoginModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    AccountRegistration registration,
    Invitations invitations,
    SellerInvitations sellerInvitations,
    IOptions<RegistrationOptions> registrationOptions,
    TimeProvider clock,
    AppDbContext db,
    ILogger<ExternalLoginModel> logger,
    IEmailSender emailSender,
    WelcomeOnboarding welcome) : PageModel
{
    public const string ExistingAccountMessage =
        "Ya tienes una cuenta con ese correo. Entra con tu contraseña y liga {0} desde Mi cuenta → Cuentas externas.";

    [BindProperty]
    public InputModel Input { get; set; }

    public string ProviderDisplayName { get; set; }

    public string ReturnUrl { get; set; }

    /// <summary>Invitación vigente de la cookie (7.1): fija el correo del alta.</summary>
    public UsableInvitation Invitation { get; set; }

    /// <summary>
    /// Invitación del dueño a un vendedor adicional (8.3): el correo del proveedor debe ser el de la invitación (P2; la
    /// liga se puede copiar por WhatsApp, así que abrirla no prueba el correo).
    /// </summary>
    public UsableSellerInvitation SellerInvitation { get; set; }

    [TempData]
    public string ErrorMessage { get; set; }

    public class InputModel : MerchantSignUpInput
    {
        [Required(ErrorMessage = "Escribe tu correo.")]
        [EmailAddress(ErrorMessage = "El correo no es válido.")]
        [Display(Name = "Correo")]
        public string Email { get; set; }
    }

    public IActionResult OnGet() => RedirectToPage("./Login");

    public IActionResult OnPost(string provider, string returnUrl = null)
    {
        // Redirige al proveedor externo.
        var redirectUrl = Url.Page("./ExternalLogin", pageHandler: "Callback", values: new { returnUrl });
        var properties = signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
        return new ChallengeResult(provider, properties);
    }

    public async Task<IActionResult> OnGetCallbackAsync(string returnUrl = null, string remoteError = null)
    {
        if (remoteError != null)
        {
            ErrorMessage = ExternalLoginErrors.Message(remoteError);
            return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
        }

        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            ErrorMessage = "No se pudo leer la información del proveedor externo.";
            return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
        }

        // Si ya tiene la cuenta externa ligada, entra directo. Siempre persistente (no hay «Recordarme»): con una
        // cookie de sesión, Android la borra cuando cierra la PWA o la saca de memoria y pide entrar otra vez.
        var result = await signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: true, bypassTwoFactor: true);
        if (result.Succeeded)
        {
            logger.LogInformation("Inicio de sesión con {LoginProvider}.", info.LoginProvider);
            return await RedirectAfterLoginAsync(returnUrl, await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey));
        }
        if (result.IsLockedOut)
        {
            return RedirectToPage("./Lockout");
        }
        if (result.IsNotAllowed)
        {
            // Vendedor adicional desactivado por el dueño (8.4) o correo sin confirmar.
            var blocked = await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
            ErrorMessage = blocked is not null && await SellerAccess.IsDeactivatedAsync(db, blocked.Id)
                ? SellerAccess.DeactivatedMessage
                : "Confirma tu correo antes de entrar. Revisa tu bandeja o reenvía la confirmación.";
            return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
        }

        // Vendedor adicional (8.3): la invitación del dueño manda sobre el candado del registro.
        SellerInvitation = await sellerInvitations.FromCookieAsync(Request);
        if (SellerInvitation is not null)
        {
            if (await SellerInvitationProblemAsync(info) is { } problem)
            {
                return await BackToSellerRegisterAsync(problem, returnUrl);
            }

            ReturnUrl = returnUrl;
            ProviderDisplayName = info.ProviderDisplayName;
            Input = new InputModel { Email = SellerInvitation.Email, OwnerName = SellerInvitation.DisplayName };
            return Page();
        }
        if (await sellerInvitations.CookieHasSellerTokenAsync(Request))
        {
            return await SellerInvitationUnusableAsync();
        }

        // No está ligada. Si el correo ya es de otra cuenta, no se liga sola.
        var providerEmail = ProviderEmail(info);
        if (providerEmail != null && await userManager.FindByEmailAsync(providerEmail) != null)
        {
            ErrorMessage = string.Format(ExistingAccountMessage, info.ProviderDisplayName);
            return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
        }

        // No tiene cuenta. Con el registro cerrado (7.1) solo sigue quien trae una invitación vigente.
        Invitation = await invitations.FromCookieAsync(Request);
        if (Invitation is null && !registrationOptions.Value.IsOpen)
        {
            return await InvitationRequiredAsync(returnUrl);
        }

        // Se le pide confirmar el correo para crearla.
        ReturnUrl = returnUrl;
        ProviderDisplayName = info.ProviderDisplayName;
        Input = new InputModel
        {
            Email = Invitation?.Email ?? providerEmail,
            OwnerName = ProviderName(info) ?? Invitation?.Name,
            ReferralCode = ReferralCookie.Read(Request) ?? Invitation?.ReferralCode, // de la liga /r/{código} (5.8)
        };
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmationAsync(string returnUrl = null)
    {
        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            ErrorMessage = "No se pudo leer la información del proveedor externo.";
            return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
        }

        SellerInvitation = await sellerInvitations.FromCookieAsync(Request);
        if (SellerInvitation is not null)
        {
            return await ConfirmSellerAsync(info, returnUrl);
        }
        if (await sellerInvitations.CookieHasSellerTokenAsync(Request))
        {
            return await SellerInvitationUnusableAsync();
        }

        Invitation = await invitations.FromCookieAsync(Request);
        if (Invitation is null && !registrationOptions.Value.IsOpen)
        {
            return await InvitationRequiredAsync(returnUrl);
        }
        if (Invitation is not null)
        {
            // El correo de la invitación manda (D3): el campo es de solo lectura y no se confía en lo que llegue.
            Input.Email = Invitation.Email;
            ModelState.Remove($"{nameof(Input)}.{nameof(Input.Email)}");
        }

        if (ModelState.IsValid && await userManager.FindByEmailAsync(Input.Email) != null)
        {
            ModelState.AddModelError(string.Empty, string.Format(ExistingAccountMessage, info.ProviderDisplayName));
        }

        if (ModelState.IsValid)
        {
            // El correo que manda el proveedor ya lo verificó él, y el de la invitación se comprobó al abrir la liga
            // (D4); si el usuario escribe otro, se confirma por correo.
            var emailConfirmed = Invitation is not null
                || string.Equals(Input.Email, ProviderEmail(info), StringComparison.OrdinalIgnoreCase);
            var user = new ApplicationUser { UserName = Input.Email, Email = Input.Email, EmailConfirmed = emailConfirmed }
                .AcceptLegalDocuments(clock.GetUtcNow(), Input.AcceptMarketing);
            var result = await registration.CreateMerchantAsync(
                user, Input.OwnerName, password: null, info, Input.ReferralCode, InvitationCookie.Read(Request));
            if (result.Succeeded)
            {
                ReferralCookie.Delete(Response);
                InvitationCookie.Delete(Response);
                logger.LogInformation("Usuario {UserId} creado con {LoginProvider}.", user.Id, info.LoginProvider);

                if (emailConfirmed)
                {
                    // Nació confirmada: la bienvenida sale ya. Si no, sale al confirmar el correo.
                    await welcome.SendAsync(user, HttpContext.RequestAborted);
                    await signInManager.SignInAsync(user, isPersistent: true, info.LoginProvider);
                    return await RedirectAfterLoginAsync(returnUrl, user);
                }

                var userId = await userManager.GetUserIdAsync(user);
                var code = await userManager.GenerateEmailConfirmationTokenAsync(user);
                code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));
                var callbackUrl = Url.Page(
                    "/Account/ConfirmEmail",
                    pageHandler: null,
                    values: new { area = "Identity", userId, code, returnUrl },
                    protocol: Request.Scheme);
                await emailSender.SendEmailAsync(Input.Email, AccountEmails.ConfirmSubject, AccountEmails.ConfirmBody(callbackUrl, PersonName.FirstName(Input.OwnerName)));

                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                return RedirectToPage("./RegisterConfirmation", new { Input.Email, returnUrl });
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(
                    error.Code == ReferralCodeMessages.UnknownCodeError ? $"{nameof(Input)}.{nameof(Input.ReferralCode)}" : string.Empty,
                    error.Description);
            }
        }

        ProviderDisplayName = info.ProviderDisplayName;
        ReturnUrl = returnUrl;
        return Page();
    }

    /// <summary>
    /// Nombre que manda el proveedor, para proponerlo en el alta: el nombre completo o, sin él, nombre y apellido.
    /// Limpio con <see cref="PersonName.Clean"/> (solo letras y espacios: «O'Brien» ⇒ «O Brien») y recortado.
    /// </summary>
    private static string ProviderName(ExternalLoginInfo info)
    {
        var name = info.Principal.FindFirstValue(ClaimTypes.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = $"{info.Principal.FindFirstValue(ClaimTypes.GivenName)} {info.Principal.FindFirstValue(ClaimTypes.Surname)}";
        }

        name = PersonName.Clean(name);
        return name.Length == 0 ? null : name[..Math.Min(name.Length, PersonName.MaxLength)].TrimEnd();
    }

    /// <summary>
    /// Sin cuenta y sin invitación con el registro cerrado: no se crea nada, se cierra la sesión del proveedor y Login
    /// muestra el aviso con la liga a la lista de espera.
    /// </summary>
    private async Task<IActionResult> InvitationRequiredAsync(string returnUrl)
    {
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        TempData[InvitationMessages.LoginNoticeKey] = InvitationMessages.Required;
        return RedirectToPage("./Login", new { ReturnUrl = returnUrl });
    }

    /// <summary>Alta del vendedor adicional con el proveedor (8.3): correo de la invitación, cuenta confirmada y ligada.</summary>
    private async Task<IActionResult> ConfirmSellerAsync(ExternalLoginInfo info, string returnUrl)
    {
        if (await SellerInvitationProblemAsync(info) is { } problem)
        {
            return await BackToSellerRegisterAsync(problem, returnUrl);
        }

        // El correo de la invitación manda (P2): el campo es de solo lectura y no se confía en lo que llegue.
        Input.Email = SellerInvitation.Email;
        Input.ReferralCode = null;
        ModelState.Remove($"{nameof(Input)}.{nameof(Input.Email)}");
        ModelState.Remove($"{nameof(Input)}.{nameof(Input.ReferralCode)}");

        if (ModelState.IsValid)
        {
            var user = new ApplicationUser { UserName = Input.Email, Email = Input.Email, EmailConfirmed = true }
                .AcceptLegalDocuments(clock.GetUtcNow(), Input.AcceptMarketing);
            var result = await registration.CreateSellerAsync(user, Input.OwnerName, password: null, info, InvitationCookie.Read(Request));
            if (result.Succeeded)
            {
                InvitationCookie.Delete(Response);
                logger.LogInformation("Vendedor adicional {UserId} creado con {LoginProvider}.", user.Id, info.LoginProvider);
                await signInManager.SignInAsync(user, isPersistent: true, info.LoginProvider);
                return await RedirectAfterLoginAsync(returnUrl, user);
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
        }

        ProviderDisplayName = info.ProviderDisplayName;
        ReturnUrl = returnUrl;
        return Page();
    }

    /// <summary>
    /// Por qué el proveedor no sirve para la invitación de vendedor adicional: otro correo (o ninguno, P2) o un correo
    /// que ya tiene cuenta (P4). <c>null</c> si sirve.
    /// </summary>
    private async Task<string> SellerInvitationProblemAsync(ExternalLoginInfo info)
    {
        if (!WaitlistEmail.AreSame(ProviderEmail(info), SellerInvitation.Email))
        {
            return string.Format(SellerInvitationMessages.EmailMismatch, SellerInvitation.Email);
        }

        return await userManager.FindByEmailAsync(SellerInvitation.Email) is null ? null : SellerInvitationMessages.EmailTaken;
    }

    /// <summary>No se crea nada: se cierra la sesión del proveedor y Register (con la invitación) muestra el aviso.</summary>
    private async Task<IActionResult> BackToSellerRegisterAsync(string message, string returnUrl)
    {
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        TempData[SellerInvitationMessages.RegisterNoticeKey] = message;
        return RedirectToPage("./Register", new { returnUrl });
    }

    /// <summary>La cookie trae una invitación de vendedor adicional que ya no sirve: se borra y se avisa.</summary>
    private async Task<IActionResult> SellerInvitationUnusableAsync()
    {
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        InvitationCookie.Delete(Response);
        return Redirect(Url.Content("~" + InvitationLinksController.SellerUnusablePath));
    }

    private static string ProviderEmail(ExternalLoginInfo info) =>
        info.Principal.FindFirstValue(ClaimTypes.Email) is { Length: > 0 } email ? email : null;

    private async Task<IActionResult> RedirectAfterLoginAsync(string returnUrl, ApplicationUser user)
    {
        // Ya no se necesita la cookie del proveedor.
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        return LocalRedirect(await PostLoginRedirect.ResolveAsync(userManager, user, returnUrl, Url.IsLocalUrl));
    }
}
