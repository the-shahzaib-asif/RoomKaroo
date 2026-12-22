using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoomIQ.Hubs;
using RoomIQ.Models;
using RoomIQ.Repositories;

namespace RoomIQ.Controllers;

[Authorize(Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminController(ReviewRepository reviews, RoomUpdates updates) : Controller
{
    [HttpGet]
    public Task<IActionResult> Index(string? status) => QueueAsync(null, status);

    [HttpGet]
    public Task<IActionResult> Hostels(string? status) => QueueAsync("Hostel", status);

    [HttpGet]
    public Task<IActionResult> Roommates(string? status) => QueueAsync("Roommate", status);

    private async Task<IActionResult> QueueAsync(string? kind, string? status)
    {
        var items = await reviews.GetAsync(kind);
        ViewData["Kind"] = kind;
        var selected = status is "Approved" or "Denied" or "Pending" || (kind == "Roommate" && status == "Unlinked");
        ViewData["Status"] = selected ? status : kind == null ? "Pending" :
            new[] { "Pending", "Approved", "Denied", "Unlinked" }.FirstOrDefault(s => items.Any(i => i.Status == s)) ?? "Pending";
        return Request.Headers.XRequestedWith == "XMLHttpRequest"
            ? PartialView("_ReviewList", items) : View("Index", items);
    }

    [HttpPost]
    public async Task<IActionResult> DecideAjax([FromForm] ReviewDecision input)
    {
        if (!ModelState.IsValid || input.Kind is not ("Hostel" or "Roommate") ||
            input.Status is not ("Approved" or "Denied") || input.Note?.Length > 160 ||
            input.Id < 1 || input.Version < 1)
            return BadRequest(new { message = "Check the submission and try again." });

        var result = await reviews.DecideAsync(input with { Note = input.Status == "Denied" ? input.Note?.Trim() : null });
        if (!result.Changed)
            return Conflict(new { message = "This submission changed. Review the latest version." });

        await Task.WhenAll(updates.ReviewAsync(),
            input.Kind == "Hostel" ? updates.ListingsAsync() : updates.RoommatesAsync(),
            result.Author == null ? Task.CompletedTask : updates.ActivityAsync(result.Author));
        return Json(new { message = input.Status == "Approved" ? "Approved and published." : "Submission denied." });
    }
}
