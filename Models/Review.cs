namespace RoomIQ.Models;

public sealed record ReviewItem(string Kind, int Id, string Title, string Author, string Area, int Price,
    string Gender, string Status, int Version, string? Note, Hostel? Hostel, string? Preferences)
{
    public static ReviewItem From(Hostel h) => new("Hostel", h.Id, h.Name, h.OwnerName, h.Area, h.Price,
        h.Gender, h.ReviewStatus, h.ReviewVersion, h.ReviewNote, h, null);

    public static ReviewItem From(RoommatePost p) => new("Roommate", p.Id, p.University, p.StudentName, p.Area,
        p.Budget, p.Gender, p.StudentId == null ? "Unlinked" : p.ReviewStatus, p.ReviewVersion, p.ReviewNote, null, p.Preferences);
}

public sealed record ReviewDecision(string Kind, int Id, int Version, string Status, string? Note);
