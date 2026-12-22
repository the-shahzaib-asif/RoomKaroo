using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using RoomIQ.Models;
using RoomIQ.Repositories;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Hubs;

// Guests receive public listing changes. Private operations always use the Identity connection.
public sealed class RoomHub(IInquiryRepository chats, ActivityRepository activity, RoomUpdates updates) : Hub
{
    private string UserId => Context.UserIdentifier ?? throw new HubException("Sign in again.");

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole("Finder") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, "students");
        if (Context.User?.IsInRole("Admin") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, "reviewers");
        await base.OnConnectedAsync();
    }

    [Authorize(Roles = "Finder,Lister")]
    public async Task SendMessage(int inquiryId, string? message, Guid clientId)
    {
        message = message?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > 2000 || clientId == Guid.Empty)
            throw new HubException("Enter a message of up to 2,000 characters.");

        var recipient = await chats.ReplyAsync(inquiryId, UserId, Context.User!.IsInRole("Lister"), message, clientId);
        if (recipient == null) throw new HubException("Conversation unavailable.");
        await updates.InquiriesAsync(recipient, UserId, inquiryId);
    }

    [Authorize(Roles = "Finder,Lister,Admin")]
    public Task<ActivitySummary> GetActivity() => activity.GetAsync(UserId);

    [Authorize(Roles = "Finder,Lister")]
    public async Task ReadMessages(int inquiryId, int through)
    {
        if (await chats.ReadAsync(inquiryId, UserId, through))
            await updates.ReadAsync(UserId, inquiryId, through);
    }

    [Authorize(Roles = "Finder,Lister,Admin")]
    public async Task ReadNotification(int id)
    {
        await activity.MarkOneReadAsync(UserId, id);
        await updates.ActivityAsync(UserId);
    }

    [Authorize(Roles = "Finder,Lister,Admin")]
    public async Task ReadNotifications(int through)
    {
        await activity.MarkReadAsync(UserId, through);
        await updates.ActivityAsync(UserId);
    }
}

public sealed class RoomUpdates(IHubContext<RoomHub> hub, ILogger<RoomUpdates> log)
{
    public Task ReviewAsync() => NotifyAsync(hub.Clients.Group("reviewers"), "ReviewChanged");
    public Task ListingsAsync() => NotifyAsync(hub.Clients.All, "ListingsChanged");
    public Task RoommatesAsync() => NotifyAsync(hub.Clients.Group("students"), "RoommatesChanged");
    public Task ReadAsync(string userId, int id, int through) =>
        NotifyAsync(hub.Clients.User(userId), "MessagesRead", id, through);
    public Task ActivityAsync(string userId) => NotifyAsync(hub.Clients.User(userId), "ActivityChanged");

    // Wake every tab of the two participants. Fetch message bodies through authorized Razor views.
    public Task InquiriesAsync(string first, string second, int inquiryId) =>
        NotifyAsync(hub.Clients.Users(first, second), "InquiriesChanged", inquiryId);

    private async Task NotifyAsync(IClientProxy recipients, string eventName, params object?[] args)
    {
        try { await recipients.SendCoreAsync(eventName, args); }
        catch (Exception ex) { log.LogWarning(ex, "Could not send {EventName}", eventName); }
    }
}
