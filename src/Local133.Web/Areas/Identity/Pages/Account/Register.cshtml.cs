// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using System.Text;
using Local133.Domain.Merchants;
using Local133.Infrastructure.Identity;
using Local133.Web.Controllers;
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

[AllowAnonymous]
public class RegisterModel(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    AccountRegistration registration,
    Invitations invitations,
    IOptions<RegistrationOptions> registrationOptions,
    TimeProvider clock,
    ILogger<RegisterModel> logger,
    IEmailSender emailSender) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; }

    public string ReturnUrl { get; set; }

    public IList<AuthenticationScheme> ExternalLogins { get; set; }

    /// <summary>Invitación vigente de la cookie (7.1): fija el correo y crea la cuenta ya confirmada.</summary>
    public UsableInvitation Invitation { get; set; }

    public class InputModel : MerchantSignUpInput
    {
        [Required(ErrorMessage = "Escribe tu correo.")]
        [EmailAddress(ErrorMessage = "El correo no es válido.")]
        [Display(Name = "Correo")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Escribe una contraseña.")]
        [StringLength(100, ErrorMessage = "La contraseña debe tener entre {2} y {1} caracteres.", MinimumLength = 8)]
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña")]
        public string Password { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirmar contraseña")]
        [Compare("Password", ErrorMessage = "Las contraseñas no coinciden.")]
        public string ConfirmPassword { get; set; }
    }

    /// <param name="codigo">Código de invitación de la liga <c>/r/{código}</c>; sin él, el de la cookie.</param>
    public async Task<IActionResult> OnGetAsync(string returnUrl = null, string codigo = null)
    {
        // Registro cerrado (7.1): sin una invitación vigente, a la lista de espera (con el código, si lo trae).
        Invitation = await invitations.FromCookieAsync(Request);
        if (Invitation is null && !registrationOptions.Value.IsOpen)
        {
            return Redirect(Url.Content("~" + RegistrationOptions.WaitlistPathFor(ReferralCookie.Proposed(Request, codigo))));
        }

        ReturnUrl = returnUrl;
        ExternalLogins = (await signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        Input = new InputModel
        {
            ReferralCode = ReferralCookie.Proposed(Request, codigo) ?? Invitation?.ReferralCode,
            Email = Invitation?.Email,
            OwnerName = Invitation?.Name,
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string returnUrl = null)
    {
        Invitation = await invitations.FromCookieAsync(Request);
        if (Invitation is null && !registrationOptions.Value.IsOpen)
        {
            // Sin cookie, o la invitación venció o se usó desde que abrió la página.
            return Redirect(Url.Content("~" + InvitationLinksController.UnusablePath));
        }
        if (Invitation is not null)
        {
            // El correo de la invitación manda (D3): el campo es de solo lectura y no se confía en lo que llegue.
            Input.Email = Invitation.Email;
            ModelState.Remove($"{nameof(Input)}.{nameof(Input.Email)}");
        }

        ReturnUrl = returnUrl;
        ExternalLogins = (await signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        if (!ModelState.IsValid)
        {
            return Page();
        }

        // Con invitación, el correo ya se comprobó al abrir la liga (D4): la cuenta nace confirmada.
        var user = new ApplicationUser { UserName = Input.Email, Email = Input.Email, EmailConfirmed = Invitation is not null }
            .AcceptLegalDocuments(clock.GetUtcNow());
        var result = await registration.CreateMerchantAsync(
            user, Input.OwnerName, Input.Password, referralCode: Input.ReferralCode, invitationToken: InvitationCookie.Read(Request));
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(
                    error.Code == ReferralCodeMessages.UnknownCodeError ? $"{nameof(Input)}.{nameof(Input.ReferralCode)}" : string.Empty,
                    error.Description);
            }
            return Page();
        }

        ReferralCookie.Delete(Response);
        InvitationCookie.Delete(Response);
        logger.LogInformation("Usuario {UserId} registrado con correo y contraseña.", user.Id);

        if (user.EmailConfirmed)
        {
            // Persistente, como el alta con proveedor: en la PWA de Android una cookie de sesión se pierde al cerrarla.
            await signInManager.SignInAsync(user, isPersistent: true);
            return LocalRedirect(await PostLoginRedirect.ResolveAsync(userManager, user, returnUrl, Url.IsLocalUrl));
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

        return RedirectToPage("RegisterConfirmation", new { email = Input.Email, returnUrl });
    }
}
