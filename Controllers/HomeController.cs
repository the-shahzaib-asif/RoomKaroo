using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoomIQ.Hubs;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Controllers;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class HomeController(IHostelRepository hostels, IRoommateRepository roommates,
    ISavedHostelRepository saves, IInquiryRepository inquiries, UserManager<ApplicationUser> users,
    RoomUpdates updates) : Controller
{
    private bool IsAjax => Request.Headers.XRequestedWith == "XMLHttpRequest";
    private string UserId => users.GetUserId(User)!;
    private bool IsOwner => User.IsInRole("Lister");

    private async Task<List<int>> LoadSavesAsync()
    {
        bool canSave = User.IsInRole("Finder");
        var ids = canSave ? (await saves.GetSavedIdsByUserAsync(UserId)).ToList() : new List<int>();
        ViewBag.CanSave = canSave;
        ViewBag.SavedIds = ids;
        return ids;
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Index()
    {
        if (IsOwner) return RedirectToAction(nameof(ListerDashboard));
        await LoadSavesAsync();
        var latest = (await hostels.GetLatestAsync()).ToList();
        return IsAjax ? PartialView("_HostelGrid", latest) : View(latest);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> FinderHome()
    {
        if (IsOwner) return RedirectToAction(nameof(ListerDashboard));
        await LoadSavesAsync();
        return View((await hostels.GetAllAsync()).ToList());
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var hostel = await hostels.GetByIdAsync(id);
        if (hostel == null) return NotFound();
        await LoadSavesAsync();
        ViewBag.RelatedHostels = (await hostels.GetRelatedAsync(hostel.Area, id)).ToList();
        return View(hostel);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> FilterHostelsAjax(string? search, string? area, string? gender,
        int? maxPrice, bool savedOnly = false)
    {
        if (!ModelState.IsValid || maxPrice is < 1 || search?.Length > 150) return BadRequest();
        if (savedOnly && !User.IsInRole("Finder")) return Forbid();
        var ids = await LoadSavesAsync();
        var results = await hostels.FilterAsync(search, area, gender, maxPrice);
        if (savedOnly) results = results.Where(h => ids.Contains(h.Id));
        ViewBag.Filtered = true;
        return PartialView("_HostelGrid", results.ToList());
    }

    [HttpPost]
    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> ToggleSaveAjax(int hostelId)
    {
        var user = await users.GetUserAsync(User);
        if (user?.Email == null) return Unauthorized();
        var saved = await saves.ToggleSaveAsync(user.Id, user.Email, hostelId);
        return saved == null ? NotFound(new { message = "Listing no longer available." }) : Json(new { saved });
    }

    [HttpPost]
    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> SendInquiryAjax(int hostelId, string? message)
    {
        message = message?.Trim();
        if (string.IsNullOrWhiteSpace(message) || message.Length > 500)
            return BadRequest(new { message = "Enter a question of up to 500 characters." });
        var student = await users.GetUserAsync(User);
        if (student == null) return Unauthorized();
        var thread = await inquiries.AddAsync(new Inquiry {
            HostelId = hostelId, StudentId = student.Id, StudentName = student.FullName, Message = message
        });
        if (thread == null) return NotFound(new { message = "Owner unavailable for this listing." });
        await updates.InquiriesAsync(thread.OwnerId, student.Id, thread.Id);
        return Json(new { success = true, url = Url.Action(nameof(Messages), new { id = thread.Id }) });
    }

    [Authorize(Roles = "Lister")]
    public async Task<IActionResult> ListerDashboard()
    {
        ViewBag.Inquiries = await inquiries.GetThreadsAsync(UserId, owner: true);
        var listings = (await hostels.GetByOwnerAsync(UserId)).ToList();
        return IsAjax ? PartialView("_OwnerPanel", listings) : View(listings);
    }

    private static bool ValidCategory(string area, string gender) =>
        area is ("Johar Town" or "Model Town" or "Anarkali" or "Gulberg") && gender is ("Boys" or "Girls");

    [HttpPost]
    [Authorize(Roles = "Lister", Policy = "PublishHostel")]
    public async Task<IActionResult> AddHostelAjax([FromForm] ListingInput? input)
    {
        if (input == null || !ModelState.IsValid || !ValidCategory(input.Area, input.Gender))
            return BadRequest(new { message = "Check the listing details, rent and number of beds." });

        var owner = await users.GetUserAsync(User);
        if (owner?.Email == null) return Unauthorized();
        var id = await hostels.AddAsync(new Hostel
        {
            OwnerId = owner.Id, OwnerEmail = owner.Email, OwnerName = owner.FullName,
            Name = input.Name.Trim(), Area = input.Area, Gender = input.Gender,
            Price = input.Price, Facilities = input.Facilities.Trim(), AvailableBeds = input.AvailableBeds,
            Address = input.Address?.Trim() ?? "", Description = input.Description?.Trim() ?? ""
        });
        await Task.WhenAll(updates.ListingsAsync(), updates.ActivityAsync(owner.Id));
        return Json(new { success = true, id });
    }

    [HttpPost]
    [Authorize(Roles = "Lister")]
    public async Task<IActionResult> DeleteHostelAjax(int id)
    {
        if (!await hostels.DeleteAsync(id, UserId)) return NotFound(new { message = "Listing unavailable." });
        await updates.ListingsAsync();
        return Json(new { success = true });
    }

    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> Roommates()
    {
        var posts = (await roommates.GetAllAsync()).ToList();
        return IsAjax ? PartialView("_RoommateList", posts) : View(posts);
    }

    [HttpPost]
    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> AddRoommateAjax(RoommateInput input)
    {
        if (!ModelState.IsValid || !ValidCategory(input.Area, input.Gender))
            return BadRequest(new { message = "Check your university, budget and preferences." });
        var student = await users.GetUserAsync(User);
        if (student == null) return Unauthorized();
        var id = await roommates.AddAsync(new RoommatePost
        {
            StudentId = student.Id, StudentName = student.FullName, University = input.University.Trim(),
            Area = input.Area, Gender = input.Gender, Budget = input.Budget, Preferences = input.Preferences.Trim()
        });
        await updates.RoommatesAsync();
        return Json(new { success = true, id });
    }

    [HttpPost]
    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> DeleteRoommateAjax(int id)
    {
        if (!await roommates.DeleteAsync(id, UserId)) return NotFound(new { message = "Post unavailable." });
        await updates.RoommatesAsync();
        return Json(new { success = true });
    }

    [Authorize(Roles = "Finder,Lister")]
    [HttpGet]
    public async Task<IActionResult> Messages(int? id, int take = 50)
    {
        if (!ModelState.IsValid || take < 1) return BadRequest();
        var threads = await inquiries.GetThreadsAsync(UserId, IsOwner);
        var active = id.HasValue ? threads.Find(t => t.Id == id) : threads.FirstOrDefault();
        if (id.HasValue && active == null) return NotFound();
        take = Math.Min(take, 5000);
        var history = active == null ? new List<ChatMessage>()
            : await inquiries.GetHistoryAsync(active.Id, UserId, take + 1);
        var hasOlder = history.Count > take;
        if (hasOlder) history.RemoveAt(take);
        history.Reverse();
        var inbox = new Inbox(threads, active, history, hasOlder);
        return IsAjax ? PartialView("_Inbox", inbox) : View(inbox);
    }

    [AllowAnonymous]
    public IActionResult Error(int? statusCode)
    {
        var status = statusCode ?? (Response.StatusCode >= 400 ? Response.StatusCode : 500);
        return View(new ErrorViewModel { StatusCode = status, RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
