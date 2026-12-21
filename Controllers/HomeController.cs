using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace RoomIQ.Controllers
{
    public class HomeController : Controller
    {
        private readonly IHostelRepository _hostelRepo;
        private readonly IRoommateRepository _roommateRepo;
        private readonly ISavedHostelRepository _savedRepo;
        private readonly IInquiryRepository _inquiryRepo;
        private readonly UserManager<ApplicationUser> _userManager;

        public HomeController(
            IHostelRepository hostelRepo,
            IRoommateRepository roommateRepo,
            ISavedHostelRepository savedRepo,
            IInquiryRepository inquiryRepo,
            UserManager<ApplicationUser> userManager)
        {
            _hostelRepo = hostelRepo;
            _roommateRepo = roommateRepo;
            _savedRepo = savedRepo;
            _inquiryRepo = inquiryRepo;
            _userManager = userManager;
        }

        /// <summary>Normalized email of the signed-in user. Safer than User.Identity.Name
        /// because legacy accounts may have a UserName that is not the email.</summary>
        private async Task<string> CurrentEmailAsync()
        {
            if (User.Identity?.IsAuthenticated != true) return string.Empty;
            var user = await _userManager.GetUserAsync(User);
            return user?.Email ?? User.Identity?.Name ?? string.Empty;
        }

        private async Task<string?> GetCurrentUserRoleAsync()
        {
            if (User.Identity?.IsAuthenticated != true) return null;
            var user = await _userManager.GetUserAsync(User);
            return user?.UserRole;
        }

        private async Task<bool> IsRoleAsync(string role) => await GetCurrentUserRoleAsync() == role;

        public async Task<IActionResult> Index()
        {
            if (await IsRoleAsync("Lister"))
                return RedirectToAction("ListerDashboard");

            var hostels = (await _hostelRepo.GetAllAsync()).Take(3).ToList();
            return View(hostels);
        }

        public async Task<IActionResult> FinderHome()
        {
            if (await IsRoleAsync("Lister"))
                return RedirectToAction("ListerDashboard");

            var hostels = await _hostelRepo.GetAllAsync();
            var canSave = await IsRoleAsync("Finder");
            ViewBag.CanSave = canSave;
            ViewBag.SavedIds = canSave
                ? (await _savedRepo.GetSavedIdsByUserAsync(await CurrentEmailAsync())).ToList()
                : new List<int>();
            return View(hostels.ToList());
        }

        public async Task<IActionResult> Details(int id)
        {
            var hostel = await _hostelRepo.GetByIdAsync(id);
            if (hostel == null) return NotFound();

            var canSave = await IsRoleAsync("Finder");
            var savedIds = canSave
                ? (await _savedRepo.GetSavedIdsByUserAsync(await CurrentEmailAsync())).ToList()
                : new List<int>();

            ViewBag.CanSave = canSave;
            ViewBag.IsSaved = savedIds.Contains(id);
            ViewBag.RelatedHostels = (await _hostelRepo.GetRelatedAsync(hostel.Area, id)).ToList();
            return View(hostel);
        }

        [HttpGet]
        public async Task<IActionResult> FilterHostelsAjax(string? search, string? area, string? gender, int? maxPrice)
        {
            var hostels = await _hostelRepo.FilterAsync(search, area, gender, maxPrice);
            return Json(hostels);
        }

        [HttpPost]
        public async Task<IActionResult> ToggleSaveAjax(int hostelId)
        {
            if (!await IsRoleAsync("Finder"))
                return StatusCode(403, new { message = "Log in with a student account to save hostels." });

            var isSaved = await _savedRepo.ToggleSaveAsync(await CurrentEmailAsync(), hostelId);
            return Json(new { saved = isSaved });
        }

        [HttpPost]
        public async Task<IActionResult> SendInquiryAjax([FromBody] Inquiry inquiry)
        {
            if (string.IsNullOrWhiteSpace(inquiry.StudentName) || string.IsNullOrWhiteSpace(inquiry.Phone))
                return BadRequest(new { message = "Name and phone are required." });

            if (inquiry.HostelId <= 0)
                return BadRequest(new { message = "Please choose a hostel to inquire about." });

            await _inquiryRepo.AddAsync(inquiry);
            return Json(new { success = true, message = "Inquiry sent to hostel owner." });
        }

        [Authorize]
        public async Task<IActionResult> ListerDashboard()
        {
            if (!await IsRoleAsync("Lister"))
                return Forbid();

            var email = await CurrentEmailAsync();
            ViewBag.Inquiries = (await _inquiryRepo.GetByOwnerAsync(email)).ToList();
            var hostels = await _hostelRepo.GetByOwnerAsync(email);
            return View(hostels.ToList());
        }

        [HttpPost]
        public async Task<IActionResult> AddHostelAjax([FromBody] Hostel hostel)
        {
            if (!await IsRoleAsync("Lister"))
                return StatusCode(403, new { message = "Only hostel owner accounts can add listings." });

            if (string.IsNullOrWhiteSpace(hostel.Name) || hostel.Price <= 0 || string.IsNullOrWhiteSpace(hostel.WhatsApp))
                return BadRequest(new { message = "Hostel name, rent and WhatsApp number are required." });

            if (hostel.WhatsApp.Any(c => !char.IsDigit(c)))
                return BadRequest(new { message = "WhatsApp number must contain digits only, for example 923001234567." });

            hostel.OwnerEmail = await CurrentEmailAsync();
            hostel.Id = await _hostelRepo.AddAsync(hostel);
            return Json(new { success = true, data = hostel });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteHostelAjax(int id)
        {
            if (!await IsRoleAsync("Lister"))
                return StatusCode(403, new { message = "Only hostel owner accounts can delete listings." });

            var deleted = await _hostelRepo.DeleteAsync(id, await CurrentEmailAsync());
            return Json(new { success = deleted });
        }

        [Authorize]
        public async Task<IActionResult> Roommates()
        {
            if (!await IsRoleAsync("Finder"))
                return Forbid();

            var posts = await _roommateRepo.GetAllAsync();
            return View(posts.ToList());
        }

        [HttpPost]
        public async Task<IActionResult> AddRoommateAjax(RoommatePost post)
        {
            if (!await IsRoleAsync("Finder"))
                return StatusCode(403, new { message = "Log in with a student account to post a roommate ad." });

            if (string.IsNullOrWhiteSpace(post.StudentName) || string.IsNullOrWhiteSpace(post.WhatsApp) || post.Budget <= 0)
                return BadRequest(new { message = "Name, WhatsApp number and a budget above 0 are required." });

            if (post.WhatsApp.Any(c => !char.IsDigit(c)))
                return BadRequest(new { message = "WhatsApp number must contain digits only, for example 923001234567." });

            post.Id = await _roommateRepo.AddAsync(post);
            return Json(new { success = true, data = post });
        }

        [Authorize]
        public async Task<IActionResult> Messages()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Index");

            ViewBag.Role = user.UserRole;
            ViewBag.UserName = user.FullName;

            if (user.UserRole == "Lister")
                ViewBag.Conversations = (await _inquiryRepo.GetByOwnerAsync(user.Email ?? "")).ToList();
            else
                ViewBag.Conversations = (await _inquiryRepo.GetByPhoneAsync(user.WhatsAppNumber)).ToList();

            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error(int? statusCode)
        {
            var status = statusCode ?? (HttpContext.Response.StatusCode >= 400 ? HttpContext.Response.StatusCode : 500);
            return View(new ErrorViewModel { StatusCode = status, RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
