// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RoomIQ.Data;
using RoomIQ.Models;

namespace RoomIQ.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IUserStore<ApplicationUser> _userStore;
        private readonly IUserEmailStore<ApplicationUser> _emailStore;
        private readonly ILogger<RegisterModel> _logger;
        private readonly ApplicationDbContext _db;

        public RegisterModel(
            UserManager<ApplicationUser> userManager,
            IUserStore<ApplicationUser> userStore,
            SignInManager<ApplicationUser> signInManager,
            ILogger<RegisterModel> logger,
            ApplicationDbContext db)
        {
            _userManager = userManager;
            _userStore = userStore;
            _emailStore = GetEmailStore();
            _signInManager = signInManager;
            _logger = logger;
            _db = db;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ReturnUrl { get; set; }

        public class InputModel
        {
            [Required, StringLength(100), Display(Name = "Full name")]
            public string FullName { get; set; }

            [Required, RegularExpression("^(Finder|Lister)$", ErrorMessage = "Choose a valid account type.")]
            [Display(Name = "Account type")]
            public string UserRole { get; set; }

            [Required]
            [EmailAddress, StringLength(150)]
            [Display(Name = "Email")]
            public string Email { get; set; }

            [Required]
            [StringLength(100, ErrorMessage = "The {0} must be at least {2} and at max {1} characters long.", MinimumLength = 6)]
            [DataType(DataType.Password)]
            [Display(Name = "Password")]
            public string Password { get; set; }

            [DataType(DataType.Password)]
            [Required, Display(Name = "Confirm password")]
            [Compare("Password", ErrorMessage = "The password and confirmation password do not match.")]
            public string ConfirmPassword { get; set; }
        }

        public IActionResult OnGet(string returnUrl = null, string userRole = null)
        {
            if (_signInManager.IsSignedIn(User)) return LocalRedirect(Url.Content("~/"));
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
            Input = new InputModel { UserRole = userRole == "Lister" ? "Lister" : "Finder" };
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            if (_signInManager.IsSignedIn(User)) return LocalRedirect(Url.Content("~/"));
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
            if (ModelState.IsValid)
            {
                var user = CreateUser();
                user.FullName = Input.FullName.Trim();
                Input.Email = Input.Email.Trim();

                await _userStore.SetUserNameAsync(user, Input.Email, CancellationToken.None);
                await _emailStore.SetEmailAsync(user, Input.Email, CancellationToken.None);
                // Keep registration and role assignment atomic.
                await using var transaction = await _db.Database.BeginTransactionAsync();
                var result = await _userManager.CreateAsync(user, Input.Password);
                if (result.Succeeded)
                    result = await _userManager.AddToRoleAsync(user, Input.UserRole);

                if (result.Succeeded)
                {
                    await transaction.CommitAsync();
                    _logger.LogInformation("User created a new account with password.");
                    await _signInManager.SignInAsync(user, isPersistent: false);
                    if (ReturnUrl != null) return LocalRedirect(ReturnUrl);
                    var owner = await _userManager.IsInRoleAsync(user, "Lister");
                    return RedirectToAction(owner ? "ListerDashboard" : "FinderHome",
                        "Home", new { area = "" });
                }

                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
            }

            return Page();
        }

        private ApplicationUser CreateUser()
        {
            try
            {
                return Activator.CreateInstance<ApplicationUser>();
            }
            catch
            {
                throw new InvalidOperationException($"Can't create an instance of '{nameof(ApplicationUser)}'. " +
                    $"Ensure that '{nameof(ApplicationUser)}' is not an abstract class and has a parameterless constructor, or alternatively " +
                    $"override the register page in /Areas/Identity/Pages/Account/Register.cshtml");
            }
        }

        private IUserEmailStore<ApplicationUser> GetEmailStore()
        {
            if (!_userManager.SupportsUserEmail)
            {
                throw new NotSupportedException("The default UI requires a user store with email support.");
            }
            return (IUserEmailStore<ApplicationUser>)_userStore;
        }
    }
}
