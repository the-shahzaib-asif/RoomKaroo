using Dapper;
using Microsoft.Data.SqlClient;
using RoomIQ.Data;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public sealed class InquiryRepository(SqlConnectionFactory connections) : IInquiryRepository
{
    public async Task<List<Inquiry>> GetThreadsAsync(string userId, bool owner)
    {
        using var conn = connections.Create();
        return (await conn.QueryAsync<Inquiry>("""
            SELECT i.Id, i.HostelId, i.RoommateId,
                CASE WHEN r.Id IS NOT NULL THEN N'Roommate · ' + r.University + N' · ' + r.Area
                     WHEN @owner=0 AND h.ReviewStatus<>'Approved' THEN N'Listing unavailable'
                     ELSE h.Name END AS HostelName,
                CASE WHEN i.StudentId=@userId THEN COALESCE(r.StudentName,h.OwnerName)
                     ELSE i.StudentName END AS PartnerName,
                COALESCE(lastMessage.Body, i.Message) AS Message,
                COALESCE(lastMessage.CreatedAt, i.CreatedAt) AS CreatedAt,
                CAST(CASE WHEN lastMessage.SenderId=@userId THEN 1 ELSE 0 END AS bit) AS Mine,
                COALESCE(h.IsArchived, r.IsArchived) AS Archived,
                CAST(CASE WHEN COALESCE(h.IsArchived,r.IsArchived)=1 OR COALESCE(h.ReviewStatus,r.ReviewStatus)<>'Approved'
                    OR COALESCE(h.OwnerId,r.StudentId) IS NULL OR i.StudentId IS NULL
                    THEN 1 ELSE 0 END AS bit) AS IsClosed,
                (SELECT COUNT(*) FROM ChatMessages m WHERE m.InquiryId=i.Id
                    AND m.RecipientId=@userId AND m.IsRead=0) AS Unread
            FROM Inquiries i
            LEFT JOIN Hostels h ON h.Id=i.HostelId
            LEFT JOIN Roommates r ON r.Id=i.RoommateId
            OUTER APPLY (SELECT TOP 1 Body, CreatedAt, SenderId FROM ChatMessages
                         WHERE InquiryId=i.Id ORDER BY Id DESC) lastMessage
            WHERE (@owner=1 AND h.OwnerId=@userId) OR (@owner=0 AND (i.StudentId=@userId OR r.StudentId=@userId))
            ORDER BY CreatedAt DESC, i.Id DESC
            """, new { userId, owner })).AsList();
    }

    public async Task<List<ChatMessage>> GetHistoryAsync(int id, string userId, int take)
    {
        using var conn = connections.Create();
        return (await conn.QueryAsync<ChatMessage>("""
            SELECT TOP (@take) Id, Body, CreatedAt,
                CAST(CASE WHEN SenderId=@userId THEN 1 ELSE 0 END AS bit) AS Mine
            FROM ChatMessages
            WHERE InquiryId=@id AND (SenderId=@userId OR RecipientId=@userId)
            ORDER BY Id DESC
            """, new { id, userId, take })).AsList();
    }

    public async Task<ThreadCreated?> AddAsync(Inquiry inquiry)
    {
        using var conn = connections.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        // Lock the subject until the initial message commits. Never trust a recipient from the browser.
        var roommate = inquiry.RoommateId.HasValue;
        var ownerId = await conn.QuerySingleOrDefaultAsync<string>(roommate
            ? "SELECT StudentId FROM Roommates WITH (UPDLOCK,HOLDLOCK) WHERE Id=@RoommateId AND IsArchived=0 AND ReviewStatus='Approved'"
            : "SELECT OwnerId FROM Hostels WITH (UPDLOCK,HOLDLOCK) WHERE Id=@HostelId AND IsArchived=0 AND ReviewStatus='Approved'",
            inquiry, tx);
        if (ownerId == null || ownerId == inquiry.StudentId) return null;
        var id = await conn.ExecuteScalarAsync<int>("""
            DECLARE @thread int = (SELECT TOP 1 Id FROM Inquiries
               WHERE (HostelId=@HostelId OR RoommateId=@RoommateId) AND StudentId=@StudentId ORDER BY Id DESC);
            IF @thread IS NULL
            BEGIN
                INSERT INTO Inquiries (HostelId,RoommateId,StudentId,StudentName,Message,CreatedAt)
                VALUES (@HostelId,@RoommateId,@StudentId,@StudentName,@Message,GETDATE());
                SET @thread=CONVERT(int,SCOPE_IDENTITY());
            END;
            INSERT INTO ChatMessages (InquiryId,SenderId,RecipientId,Body)
                VALUES (@thread,@StudentId,@ownerId,@Message);
            IF @RoommateId IS NULL
                INSERT INTO Notifications (UserId,Title,InquiryId,IsRead)
                VALUES (@StudentId,N'Inquiry sent successfully',@thread,1),
                       (@ownerId,N'New inquiry from ' + @StudentName,@thread,0);
            ELSE
                INSERT INTO Notifications (UserId,Title,InquiryId,IsRead)
                VALUES (@ownerId,N'Roommate inquiry from ' + @StudentName,@thread,0);
            SELECT @thread;
            """, new { inquiry.HostelId, inquiry.RoommateId, inquiry.StudentId, inquiry.StudentName, inquiry.Message, ownerId }, tx);
        await tx.CommitAsync();
        return new(id, ownerId);
    }

    public async Task<string?> ReplyAsync(int id, string senderId, bool owner, string body, Guid clientId)
    {
        using var conn = connections.Create();
        var args = new { id, senderId, owner, body, clientId };
        // Authorize and insert in one statement. The unique index arbitrates retries without
        // taking serializable range locks on other senders' client IDs.
        const string insert = """
            INSERT INTO ChatMessages (InquiryId,SenderId,RecipientId,Body,ClientId)
            OUTPUT INSERTED.RecipientId
            SELECT i.Id,@senderId,CASE WHEN i.StudentId=@senderId THEN COALESCE(h.OwnerId,r.StudentId)
                       ELSE i.StudentId END,@body,@clientId
            FROM Inquiries i WITH (UPDLOCK)
            LEFT JOIN Hostels h WITH (HOLDLOCK) ON h.Id=i.HostelId
            LEFT JOIN Roommates r WITH (HOLDLOCK) ON r.Id=i.RoommateId
            WHERE i.Id=@id AND COALESCE(h.IsArchived,r.IsArchived)=0 AND COALESCE(h.ReviewStatus,r.ReviewStatus)='Approved'
              AND i.StudentId<>COALESCE(h.OwnerId,r.StudentId)
              AND ((@owner=1 AND h.OwnerId=@senderId) OR (@owner=0 AND (i.StudentId=@senderId OR r.StudentId=@senderId)));
            """;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await conn.QuerySingleOrDefaultAsync<string>(insert, args);
            }
            catch (SqlException ex) when (ex.Number == 1205 && attempt < 2)
            {
                // SQL Server rolled back the statement. Retry with the same client ID.
                await Task.Delay(Random.Shared.Next(30, 120) * (attempt + 1));
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                // A lost acknowledgement may have caused a second send of this exact message.
                return await conn.QuerySingleOrDefaultAsync<string>("""
                    SELECT RecipientId FROM ChatMessages
                    WHERE SenderId=@senderId AND ClientId=@clientId AND InquiryId=@id
                      AND Body COLLATE Latin1_General_100_BIN2 = @body
                    """, args);
            }
        }
    }

    public async Task<bool> ReadAsync(int id, string userId, int through)
    {
        using var conn = connections.Create();
        return await conn.ExecuteAsync("""
            UPDATE ChatMessages SET IsRead=1
            WHERE InquiryId=@id AND RecipientId=@userId AND Id<=@through AND IsRead=0
            """, new { id, userId, through }) > 0;
    }
}
