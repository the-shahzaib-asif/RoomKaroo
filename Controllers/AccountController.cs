using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoomIQ.Data;
using RoomIQ.Models;

namespace RoomIQ.Controllers;

public class AccountController(UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn, ApplicationDbContext db) : Controller
{
    private IActionResult Landing(bool owner, string? returnUrl = null)
    {
        if (Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction(owner ? "ListerDashboard" : "FinderHome", "Home");
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return Landing(User.IsInRole("Lister"));
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string? email, string? password, string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return Landing(User.IsInRole("Lister"));
        email = email?.Trim();
        if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrEmpty(password))
        {
            var user = await users.FindByEmailAsync(email);
            if (user != null)
            {
                var result = await signIn.PasswordSignInAsync(user, password, false, lockoutOnFailure: true);
                if (result.Succeeded) return Landing(await users.IsInRoleAsync(user, "Lister"), returnUrl);
                if (result.IsLockedOut) ViewBag.Error = "Too many attempts. Please try again in a few minutes.";
            }
        }
        ViewBag.Error ??= "Invalid email or password.";
        ViewBag.Email = email;
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpGet]
    public IActionResult Signup(string? userRole, string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return Landing(User.IsInRole("Lister"));
        ViewBag.Role = userRole == "Lister" ? "Lister" : "Finder";
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Signup(string? fullName, string? email, string? password,
        string? userRole, string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return Landing(User.IsInRole("Lister"));
        fullName = fullName?.Trim();
        email = email?.Trim();
        ViewBag.FullName = fullName;
        ViewBag.Email = email;
        ViewBag.Role = userRole;
        ViewBag.ReturnUrl = returnUrl;

        if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 100 ||
            string.IsNullOrWhiteSpace(email) || email.Length > 150 || !new EmailAddressAttribute().IsValid(email) ||
            string.IsNullOrWhiteSpace(password) || userRole is not ("Finder" or "Lister"))
        {
            ViewBag.Error = "Enter your name, email, password and account type.";
            return View();
        }

        var user = new ApplicationUser { UserName = email, Email = email, FullName = fullName, UserRole = userRole };
        await using var transaction = await db.Database.BeginTransactionAsync();
        var result = await users.CreateAsync(user, password);
        if (result.Succeeded) result = await users.AddToRoleAsync(user, userRole);
        if (!result.Succeeded)
        {
            ViewBag.Error = string.Join(" ", result.Errors.Select(e => e.Description));
            return View();
        }
        await transaction.CommitAsync();
        await signIn.SignInAsync(user, isPersistent: false);
        return Landing(userRole == "Lister", returnUrl);
    }

    public IActionResult AccessDenied() => View();

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }
}
