// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using Local133.Infrastructure.Identity;
using Local133.Infrastructure.Persistence;
using Local133.Web.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Local133.Web.Areas.Identity.Pages.Account;

[AllowAnonymous]
[SignedInAntiforgeryRedirect]
public class LoginModel(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    AppDbContext db,
    ILogger<LoginModel> logger) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; }

    public IList<AuthenticationScheme> ExternalLogins { get; set; }

    public string ReturnUrl { get; set; }

    [TempData]
    public string ErrorMessage { get; set; }

    /// <summary>La sesión anterior se cerró porque se abrió en otro dispositivo (8.1, <c>?sesion=otro-dispositivo</c>).</summary>
    public bool SessionEnded { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "Escribe tu correo.")]
        [EmailAddress(ErrorMessage = "El correo no es válido.")]
        [Display(Name = "Correo")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Escribe tu contraseña.")]
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña")]
        public string Password { get; set; }

        [Display(Name = "Mantener la sesión iniciada")]
        public bool RememberMe { get; set; }
    }

    public async Task OnGetAsync(string returnUrl = null, [FromQuery(Name = SingleSession.QueryKey)] string session = null)
    {
        SessionEnded = session == SingleSession.QueryValue;

        if (!string.IsNullOrEmpty(ErrorMessage))
        {
            ModelState.AddModelError(string.Empty, ErrorMessage);
        }

        // Limpia la cookie externa para empezar un login limpio.
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

        ExternalLogins = (await signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        ReturnUrl = returnUrl;
    }

    public async Task<IActionResult> OnPostAsync(string returnUrl = null)
    {
        ExternalLogins = (await signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        ReturnUrl = returnUrl;

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var result = await signInManager.PasswordSignInAsync(Input.Email, Input.Password, Input.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            logger.LogInformation("Inicio de sesión con contraseña.");
            // El returnUrl solo se respeta si es del área del rol (un vendedor que venía de /admin va a /app).
            var user = await userManager.FindByEmailAsync(Input.Email);
            return LocalRedirect(await PostLoginRedirect.ResolveAsync(userManager, user, returnUrl, Url.IsLocalUrl));
        }
        if (result.IsLockedOut)
        {
            logger.LogWarning("Cuenta bloqueada por intentos fallidos.");
            return RedirectToPage("./Lockout");
        }
        if (result.IsNotAllowed)
        {
            // Vendedor adicional desactivado (8.4): el aviso solo con la contraseña correcta, para no revelar nada más.
            var user = await userManager.FindByEmailAsync(Input.Email);
            if (user is not null && await SellerAccess.IsDeactivatedAsync(db, user.Id))
            {
                ModelState.AddModelError(string.Empty, await userManager.CheckPasswordAsync(user, Input.Password)
                    ? SellerAccess.DeactivatedMessage
                    : "Correo o contraseña incorrectos.");
                return Page();
            }

            // Correo sin confirmar.
            ModelState.AddModelError(string.Empty, "Confirma tu correo antes de entrar. Revisa tu bandeja o reenvía la confirmación.");
            return Page();
        }

        ModelState.AddModelError(string.Empty, "Correo o contraseña incorrectos.");
        return Page();
    }
}
