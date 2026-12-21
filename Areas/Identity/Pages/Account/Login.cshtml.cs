// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RoomIQ.Models;

namespace RoomIQ.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class LoginModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ILogger<LoginModel> _logger;

        public LoginModel(SignInManager<ApplicationUser> signInManager, ILogger<LoginModel> logger)
        {
            _signInManager = signInManager;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ReturnUrl { get; set; }

        public class InputModel
        {
            [Required]
            [EmailAddress]
            public string Email { get; set; }

            [Required]
            [DataType(DataType.Password)]
            public string Password { get; set; }

            [Display(Name = "Remember me?")]
            public bool RememberMe { get; set; }
        }

        public async Task<IActionResult> OnGetAsync(string returnUrl = null)
        {
            if (_signInManager.IsSignedIn(User)) return LocalRedirect(Url.Content("~/"));
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            if (_signInManager.IsSignedIn(User)) return LocalRedirect(Url.Content("~/"));
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;

            if (ModelState.IsValid)
            {
                var user = await _signInManager.UserManager.FindByEmailAsync(Input.Email.Trim());
                var result = user == null ? Microsoft.AspNetCore.Identity.SignInResult.Failed :
                    await _signInManager.PasswordSignInAsync(user, Input.Password, Input.RememberMe, lockoutOnFailure: true);
                if (result.Succeeded)
                {
                    _logger.LogInformation("User logged in.");
                    if (await _signInManager.UserManager.IsInRoleAsync(user, "Admin"))
                        return RedirectToAction("Index", "Admin", new { area = "" });
                    if (ReturnUrl != null) return LocalRedirect(ReturnUrl);
                    var owner = await _signInManager.UserManager.IsInRoleAsync(user, "Lister");
                    return RedirectToAction(owner ? "ListerDashboard" : "FinderHome", "Home", new { area = "" });
                }
                if (result.IsLockedOut)
                {
                    _logger.LogWarning("User account locked out.");
                    return RedirectToPage("./Lockout");
                }
                else
                {
                    ModelState.AddModelError(string.Empty, "Invalid email or password.");
                    return Page();
                }
            }

            return Page();
        }
    }
}
