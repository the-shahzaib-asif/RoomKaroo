using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoomIQ.Hubs;
using RoomIQ.Services;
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
    private bool IsAdmin => User.IsInRole("Admin");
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
        if (IsAdmin) return RedirectToAction("Index", "Admin");
        if (IsOwner) return RedirectToAction(nameof(ListerDashboard));
        await LoadSavesAsync();
        var latest = (await hostels.GetLatestAsync()).ToList();
        return IsAjax ? PartialView("_HostelGrid", latest) : View(latest);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> FinderHome()
    {
        if (IsAdmin) return RedirectToAction("Index", "Admin");
        if (IsOwner) return RedirectToAction(nameof(ListerDashboard));
        await LoadSavesAsync();
        var listings = (await hostels.GetAllAsync()).ToList();
        ViewBag.Areas = listings.Select(x => x.Area);
        return View(listings);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> AreasAjax() =>
        PartialView("_AreaOptions", (await hostels.GetAreasAsync()).ToList());

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Photo(int id, int position)
    {
        if (!ModelState.IsValid || position is < 0 or > 5) return NotFound();
        var content = await hostels.GetPhotoAsync(id, position, IsOwner ? UserId : null, IsAdmin);
        if (content == null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(content, "image/jpeg");
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var hostel = await hostels.GetByIdAsync(id, IsOwner ? UserId : null, IsAdmin);
        if (hostel == null) return NotFound();
        await LoadSavesAsync();
        if (!IsAdmin && !IsOwner)
            ViewBag.RelatedHostels = (await hostels.GetRelatedAsync(hostel.Area, id)).ToList();
        return IsAjax ? PartialView("_HostelDetails", hostel) : View(hostel);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> FilterHostelsAjax(string? search, string? area, string? gender,
        int? maxPrice, bool savedOnly = false)
    {
        if (IsOwner) return Forbid();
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
        var listings = (await hostels.GetByOwnerAsync(UserId)).ToList();
        return IsAjax ? PartialView("_OwnerPanel", listings) : View(listings);
    }

    [HttpGet, Authorize(Roles = "Lister", Policy = "PublishHostel")]
    public async Task<IActionResult> ListHostel()
    {
        ViewBag.Areas = await hostels.GetAreasAsync();
        return View();
    }

    [HttpGet, Authorize(Roles = "Lister", Policy = "PublishHostel")]
    public async Task<IActionResult> EditHostel(int id)
    {
        var hostel = await hostels.GetByIdAsync(id, UserId);
        if (hostel == null || hostel.OwnerId != UserId) return NotFound();
        ViewBag.Areas = await hostels.GetAreasAsync();
        return View("ListHostel", hostel);
    }

    [HttpPost, RequestSizeLimit(27_000_000)]
    [Authorize(Roles = "Lister", Policy = "PublishHostel")]
    public Task<IActionResult> AddHostelAjax([FromForm] ListingInput? input) => SaveListingAsync(input, null);

    [HttpPost, RequestSizeLimit(27_000_000)]
    [Authorize(Roles = "Lister", Policy = "PublishHostel")]
    public Task<IActionResult> EditHostelAjax(int id, [FromForm] ListingInput? input) => SaveListingAsync(input, id);

    private async Task<IActionResult> SaveListingAsync(ListingInput? input, int? listingId)
    {
        if (input == null || !ModelState.IsValid || input.Gender is not ("Boys" or "Girls"))
            return BadRequest(new { message = "Enter a hostel name, area, rent and at least one available bed." });

        var area = string.Join(" ", input.Area.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (area.Equals("All", StringComparison.OrdinalIgnoreCase) || !area.Any(char.IsLetter))
            return BadRequest(new { message = "Enter the name of an area in Lahore." });
        var facilities = string.Join(", ", input.Amenities.Concat((input.Facilities ?? "").Split(','))
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase));
        if (facilities.Length is 0 or > 300)
            return BadRequest(new { message = "Select or enter amenities, up to 300 characters in total." });

        if (input.Photos.Count > 6)
            return BadRequest(new { message = "Select up to six photos." });
        var photos = new List<byte[]>();
        foreach (var photo in input.Photos)
        {
            var bytes = await HostelPhoto.EncodeAsync(photo, HttpContext.RequestAborted);
            if (bytes == null)
                return BadRequest(new { message = "Use valid JPG, PNG or WebP photos up to 4 MB and 24 megapixels each." });
            photos.Add(bytes);
        }

        var owner = await users.GetUserAsync(User);
        if (owner?.Email == null) return Unauthorized();
        var listing = new Hostel
        {
            Id = listingId ?? 0, OwnerId = owner.Id, OwnerEmail = owner.Email, OwnerName = owner.FullName,
            Name = input.Name.Trim(), Area = area, Gender = input.Gender,
            Price = input.Price, Facilities = facilities, AvailableBeds = input.AvailableBeds,
            Address = input.Address?.Trim() ?? "", Description = input.Description?.Trim() ?? ""
        };
        if (listingId.HasValue)
        {
            if (!await hostels.UpdateAsync(listing, photos))
                return NotFound(new { message = "Listing unavailable." });
            await updates.ListingsAsync();
        }
        else
        {
            listing.Id = await hostels.AddAsync(listing, photos);
            await Task.WhenAll(updates.ListingsAsync(), updates.ActivityAsync(owner.Id));
        }
        await updates.ReviewAsync();
        return Json(new { success = true, id = listing.Id, url = Url.Action(nameof(Details), new { id = listing.Id }) });
    }

    [HttpPost]
    [Authorize(Roles = "Lister")]
    public async Task<IActionResult> DeleteHostelAjax(int id)
    {
        if (!await hostels.DeleteAsync(id, UserId)) return NotFound(new { message = "Listing unavailable." });
        await Task.WhenAll(updates.ListingsAsync(), updates.ReviewAsync());
        return Json(new { success = true });
    }

    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> Roommates()
    {
        var posts = (await roommates.GetAllAsync(UserId)).ToList();
        return IsAjax ? PartialView("_RoommateList", posts) : View(posts);
    }

    [HttpPost]
    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> AddRoommateAjax(RoommateInput input)
    {
        if (!ModelState.IsValid || input.Gender is not ("Boys" or "Girls") || !input.Area.Any(char.IsLetter))
            return BadRequest(new { message = "Check your university, budget and preferences." });
        var student = await users.GetUserAsync(User);
        if (student == null) return Unauthorized();
        var id = await roommates.AddAsync(new RoommatePost
        {
            StudentId = student.Id, StudentName = student.FullName, University = input.University.Trim(),
            Area = input.Area, Gender = input.Gender, Budget = input.Budget, Preferences = input.Preferences.Trim()
        });
        await Task.WhenAll(updates.RoommatesAsync(), updates.ReviewAsync());
        return Json(new { success = true, id });
    }

    [HttpPost]
    [Authorize(Roles = "Finder")]
    public async Task<IActionResult> DeleteRoommateAjax(int id)
    {
        if (!await roommates.DeleteAsync(id, UserId)) return NotFound(new { message = "Post unavailable." });
        await Task.WhenAll(updates.RoommatesAsync(), updates.ReviewAsync());
        return Json(new { success = true });
    }

    [HttpPost, Authorize(Roles = "Finder")]
    public async Task<IActionResult> ContactRoommateAjax(int id, string? message)
    {
        message = message?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > 500)
            return BadRequest(new { message = "Enter a message of up to 500 characters." });
        var student = await users.GetUserAsync(User);
        if (student == null) return Unauthorized();
        var thread = await inquiries.AddAsync(new Inquiry {
            RoommateId = id, StudentId = student.Id, StudentName = student.FullName, Message = message
        });
        if (thread == null) return NotFound(new { message = "This student is unavailable." });
        await updates.InquiriesAsync(thread.OwnerId, student.Id, thread.Id);
        return Json(new { url = Url.Action(nameof(Messages), new { id = thread.Id }) });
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
