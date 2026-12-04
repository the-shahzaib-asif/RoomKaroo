using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoomIQ.Models;
using System.Linq;
using System.Threading.Tasks;

namespace RoomIQ.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public AccountController(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager)
        {
            _userManager = userManager;
            _signInManager = signInManager;
        }

        [HttpGet]
        public IActionResult Login() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string email, string password)
        {
            var result = await _signInManager.PasswordSignInAsync(email, password, isPersistent: true, lockoutOnFailure: false);
            if (result.Succeeded)
            {
                var user = await _userManager.FindByEmailAsync(email);
                if (user?.UserRole == "Lister")
                    return RedirectToAction("ListerDashboard", "Home");

                return RedirectToAction("FinderHome", "Home");
            }

            ViewBag.Error = "Invalid email or password.";
            ViewBag.Email = email;
            return View();
        }

        [HttpGet]
        public IActionResult Signup() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Signup(string fullName, string email, string password, string userRole, string whatsAppNumber)
        {
            var role = userRole == "Lister" ? "Lister" : "Finder";

            if (string.IsNullOrWhiteSpace(whatsAppNumber) || whatsAppNumber.Any(c => !char.IsDigit(c)))
            {
                ViewBag.Error = "WhatsApp number must contain digits only, for example 923001234567.";
                return SignupFormWithValues(fullName, email, whatsAppNumber, role);
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = fullName,
                UserRole = role,
                WhatsAppNumber = whatsAppNumber
            };

            var result = await _userManager.CreateAsync(user, password);
            if (result.Succeeded)
            {
                await _signInManager.SignInAsync(user, isPersistent: true);
                if (role == "Lister")
                    return RedirectToAction("ListerDashboard", "Home");

                return RedirectToAction("FinderHome", "Home");
            }

            ViewBag.Error = string.Join(" ", result.Errors.Select(e => e.Description));
            return SignupFormWithValues(fullName, email, whatsAppNumber, role);
        }

        private IActionResult SignupFormWithValues(string fullName, string email, string whatsAppNumber, string role)
        {
            ViewBag.FullName = fullName;
            ViewBag.Email = email;
            ViewBag.WhatsAppNumber = whatsAppNumber;
            ViewBag.Role = role;
            return View();
        }

        public IActionResult AccessDenied() => View();

        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }
    }
}
