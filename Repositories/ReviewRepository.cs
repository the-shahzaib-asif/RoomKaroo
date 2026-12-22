using Dapper;
using RoomIQ.Data;
using RoomIQ.Models;

namespace RoomIQ.Repositories;

public sealed class ReviewRepository(SqlConnectionFactory connections)
{
    public async Task<List<ReviewItem>> GetAsync(string? kind)
    {
        using var db = connections.Create();
        using var rows = await db.QueryMultipleAsync($"""
            SELECT {HostelRepository.Columns} FROM Hostels WHERE IsArchived=0 AND (@kind IS NULL OR @kind='Hostel');
            SELECT Id,StudentId,StudentName,University,Area,Gender,Budget,Preferences,ReviewStatus,ReviewVersion,ReviewNote
            FROM Roommates WHERE IsArchived=0 AND (@kind='Roommate' OR (@kind IS NULL AND StudentId IS NOT NULL));
            SELECT n.ReviewKind, n.ReviewId, MAX(n.Id) AS Sequence
            FROM Notifications n JOIN AspNetUserRoles ur ON ur.UserId=n.UserId
            JOIN AspNetRoles r ON ur.RoleId=r.Id
            WHERE r.NormalizedName='ADMIN' AND n.ReviewId IS NOT NULL AND (@kind IS NULL OR n.ReviewKind=@kind)
            GROUP BY n.ReviewKind, n.ReviewId;
            """, new { kind });
        var listings = await rows.ReadAsync<Hostel>();
        var ads = await rows.ReadAsync<RoommatePost>();
        // Both submission types share the admin notification sequence, including resubmissions.
        var sequence = (await rows.ReadAsync<(string Kind, int Id, int Sequence)>())
            .ToDictionary(row => (row.Kind, row.Id), row => row.Sequence);
        return listings.Select(ReviewItem.From).Concat(ads.Select(ReviewItem.From))
            .OrderByDescending(item => sequence.GetValueOrDefault((item.Kind, item.Id)))
            .ThenByDescending(item => item.Id).ToList();
    }

    // Run with the post write so a failed save cannot leave a spurious admin alert.
    internal static async Task UpdateQueueAsync(System.Data.IDbTransaction tx, string kind, int id, string? title = null)
    {
        await tx.Connection!.ExecuteAsync("""
            UPDATE n SET IsRead=1 FROM Notifications n
            JOIN AspNetUserRoles ur ON ur.UserId=n.UserId JOIN AspNetRoles r ON r.Id=ur.RoleId
            WHERE r.NormalizedName='ADMIN' AND n.ReviewKind=@kind AND n.ReviewId=@id AND n.IsRead=0;

            IF @title IS NOT NULL
                INSERT INTO Notifications(UserId,Title,ReviewKind,ReviewId)
                SELECT ur.UserId,@title,@kind,@id FROM AspNetUserRoles ur
                JOIN AspNetRoles r ON r.Id=ur.RoleId WHERE r.NormalizedName='ADMIN';
            """, new { kind, id, title }, tx);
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
            WHERE Id=@Id AND StudentId IS NOT NULL AND IsArchived=0 AND ReviewVersion=@Version AND ReviewStatus<>@Status
            """, decision, tx);
        if (subject == null) return (false, null);
        await UpdateQueueAsync(tx, decision.Kind, decision.Id);
        if (subject.AuthorId != null)
        {
            var kind = decision.Kind == "Hostel" ? "Hostel listing" : "Roommate ad";
            var title = $"{kind} {decision.Status.ToLowerInvariant()} · {subject.Title}";
            await db.ExecuteAsync("""
                INSERT INTO Notifications(UserId,Title,ReviewKind,ReviewId,IsRead) VALUES (@AuthorId,@title,@Kind,@Id,0)
                """, new { subject.AuthorId, title, decision.Kind, decision.Id }, tx);
        }
        await tx.CommitAsync();
        return (true, subject.AuthorId);
    }
}
