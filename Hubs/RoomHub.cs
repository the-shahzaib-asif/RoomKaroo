using Microsoft.AspNetCore.SignalR;

namespace RoomIQ.Hubs;

// This hub offers no client-invokable operations. Notifications contain no records.
// Each recipient fetches their own authorized HTML from MVC.
public sealed class RoomHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole("Finder") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, "students");
        await base.OnConnectedAsync();
    }
}

public sealed class RoomUpdates(IHubContext<RoomHub> hub, ILogger<RoomUpdates> log)
{
    public Task ListingsAsync() => NotifyAsync(hub.Clients.All, "ListingsChanged");
    public Task RoommatesAsync() => NotifyAsync(hub.Clients.Group("students"), "RoommatesChanged");
    public Task InquiriesAsync(string ownerId, string studentId) =>
        NotifyAsync(hub.Clients.Users(ownerId, studentId), "InquiriesChanged");

    private async Task NotifyAsync(IClientProxy recipients, string eventName)
    {
        // A failed notification must not prompt a duplicate retry of a committed write.
        try { await recipients.SendAsync(eventName); }
        catch (Exception ex) { log.LogWarning(ex, "Could not send {EventName}", eventName); }
    }
}
