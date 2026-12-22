// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RoomIQ.Data;
using RoomIQ.Models;

namespace RoomIQ.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class RegisterModel : PageModel
    {
        private const string EmailInUse = "This email is already registered. Please sign in.";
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
            if (string.Equals(Input.Email?.Trim(), DbInitializer.AdminEmail, StringComparison.OrdinalIgnoreCase))
                ModelState.AddModelError("Input.Email", "This address is reserved.");
            if (!ModelState.IsValid) return Page();

            // Retry the complete operation on a SQL deadlock. Authentication only happens after commit.
            var strategy = _db.Database.CreateExecutionStrategy();
            ApplicationUser user;
            IdentityResult result;
            try
            {
                (user, result) = await strategy.ExecuteAsync(RegisterWithRoleAsync);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
            {
                ModelState.AddModelError("Input.Email", EmailInUse);
                return Page();
            }
            catch (RetryLimitExceededException ex)
            {
                _logger.LogWarning(ex, "Registration temporarily unavailable.");
                ModelState.AddModelError(string.Empty, "Registration is busy. Please try again in a moment.");
                return Page();
            }

            if (!result.Succeeded)
            {
                // The email is also the Identity username. Show a single field error for either duplicate.
                var duplicate = false;
                foreach (var error in result.Errors)
                {
                    if (error.Code is nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.DuplicateEmail))
                        duplicate = true;
                    else
                        ModelState.AddModelError(string.Empty, error.Description);
                }
                if (duplicate) ModelState.AddModelError("Input.Email", EmailInUse);
                return Page();
            }

            await _signInManager.SignInAsync(user, isPersistent: false);
            TempData["Registered"] = true;
            if (ReturnUrl != null) return LocalRedirect(ReturnUrl);
            var owner = await _userManager.IsInRoleAsync(user, "Lister");
            return RedirectToAction(owner ? "ListerDashboard" : "FinderHome", "Home", new { area = "" });
        }

        private async Task<(ApplicationUser, IdentityResult)> RegisterWithRoleAsync()
        {
            // Discard tracked entities from a rolled-back attempt before creating the next user.
            _db.ChangeTracker.Clear();
            var user = new ApplicationUser { FullName = Input.FullName.Trim() };
            var email = Input.Email.Trim();
            var cancellation = HttpContext.RequestAborted;
            await _userStore.SetUserNameAsync(user, email, cancellation);
            await _emailStore.SetEmailAsync(user, email, cancellation);
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellation);
            var result = await _userManager.CreateAsync(user, Input.Password);
            if (result.Succeeded)
                result = await _userManager.AddToRoleAsync(user, Input.UserRole);
            if (result.Succeeded)
            {
                await _db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Notifications(UserId,Title,IsRead) VALUES ({user.Id}, N'Account created successfully',1)", cancellation);
                await transaction.CommitAsync(cancellation);
            }
            return (user, result);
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
