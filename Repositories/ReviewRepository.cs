using Dapper;
using RoomIQ.Data;
using RoomIQ.Models;

namespace RoomIQ.Repositories;

public sealed class ReviewRepository(SqlConnectionFactory connections)
{
    public async Task<List<ReviewItem>> GetAsync()
    {
        using var db = connections.Create();
        using var rows = await db.QueryMultipleAsync($"""
            SELECT {HostelRepository.Columns} FROM Hostels WHERE IsArchived=0 ORDER BY Id DESC;
            SELECT Id,StudentName,University,Area,Gender,Budget,Preferences,ReviewStatus,ReviewVersion,ReviewNote
            FROM Roommates WHERE IsArchived=0 ORDER BY Id DESC;
            """);
        var listings = await rows.ReadAsync<Hostel>();
        var ads = await rows.ReadAsync<RoommatePost>();
        return listings.Select(ReviewItem.From).Concat(ads.Select(ReviewItem.From)).ToList();
    }

    private sealed class Subject
    {
        public string? AuthorId { get; set; }
        public string Title { get; set; } = "";
    }

    public async Task<(bool Changed, string? Author)> DecideAsync(ReviewDecision decision)
    {
        using var db = connections.Create();
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        // A decision applies only to the exact submission the administrator reviewed.
        var subject = await db.QuerySingleOrDefaultAsync<Subject>(decision.Kind == "Hostel" ? """
            UPDATE Hostels SET ReviewStatus=@Status, ReviewVersion=ReviewVersion+1, ReviewNote=@Note
            OUTPUT INSERTED.OwnerId AS AuthorId, INSERTED.Name AS Title
            WHERE Id=@Id AND IsArchived=0 AND ReviewVersion=@Version AND ReviewStatus<>@Status
            """ : """
            UPDATE Roommates SET ReviewStatus=@Status, ReviewVersion=ReviewVersion+1, ReviewNote=@Note
            OUTPUT INSERTED.StudentId AS AuthorId, INSERTED.University AS Title
            WHERE Id=@Id AND IsArchived=0 AND ReviewVersion=@Version AND ReviewStatus<>@Status
            """, decision, tx);
        if (subject == null) return (false, null);
        if (subject.AuthorId != null)
        {
            var kind = decision.Kind == "Hostel" ? "Hostel listing" : "Roommate ad";
            var title = $"{kind} {decision.Status.ToLowerInvariant()} · {subject.Title}";
            await db.ExecuteAsync("""
                INSERT INTO Notifications(UserId,Title,ReviewKind,IsRead) VALUES (@AuthorId,@title,@Kind,0)
                """, new { subject.AuthorId, title, decision.Kind }, tx);
        }
        await tx.CommitAsync();
        return (true, subject.AuthorId);
    }
}
