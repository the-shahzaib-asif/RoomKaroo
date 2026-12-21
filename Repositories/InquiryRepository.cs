using Dapper;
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
            SELECT i.Id, i.HostelId, h.Name AS HostelName, h.OwnerName, i.StudentName,
                COALESCE(lastMessage.Body, i.Message) AS Message,
                COALESCE(lastMessage.CreatedAt, i.CreatedAt) AS CreatedAt,
                CAST(CASE WHEN lastMessage.SenderId=@userId THEN 1 ELSE 0 END AS bit) AS Mine,
                h.IsArchived AS Archived,
                CAST(CASE WHEN h.IsArchived=1 OR h.OwnerId IS NULL OR i.StudentId IS NULL
                    THEN 1 ELSE 0 END AS bit) AS IsClosed,
                (SELECT COUNT(*) FROM ChatMessages m WHERE m.InquiryId=i.Id
                    AND m.RecipientId=@userId AND m.IsRead=0) AS Unread
            FROM Inquiries i JOIN Hostels h ON h.Id=i.HostelId
            OUTER APPLY (SELECT TOP 1 Body, CreatedAt, SenderId FROM ChatMessages
                         WHERE InquiryId=i.Id ORDER BY Id DESC) lastMessage
            WHERE (@owner=1 AND h.OwnerId=@userId) OR (@owner=0 AND i.StudentId=@userId)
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
        // Serialize the first question for each listing so repeat inquiries reuse the conversation.
        var ownerId = await conn.QuerySingleOrDefaultAsync<string>("""
            SELECT OwnerId FROM Hostels WITH (UPDLOCK,HOLDLOCK) WHERE Id=@HostelId AND IsArchived=0
            """, inquiry, tx);
        if (ownerId == null || ownerId == inquiry.StudentId) return null;
        var id = await conn.ExecuteScalarAsync<int>("""
            DECLARE @thread int = (SELECT TOP 1 Id FROM Inquiries
               WHERE HostelId=@HostelId AND StudentId=@StudentId ORDER BY Id DESC);
            IF @thread IS NULL
            BEGIN
                INSERT INTO Inquiries (HostelId,StudentId,StudentName,Message,CreatedAt)
                VALUES (@HostelId,@StudentId,@StudentName,@Message,GETDATE());
                SET @thread=CONVERT(int,SCOPE_IDENTITY());
            END;
            INSERT INTO ChatMessages (InquiryId,SenderId,RecipientId,Body)
                VALUES (@thread,@StudentId,@ownerId,@Message);
            INSERT INTO Notifications (UserId,Title,InquiryId)
                VALUES (@StudentId,N'Inquiry sent successfully',@thread),
                       (@ownerId,N'New inquiry from ' + @StudentName,@thread);
            SELECT @thread;
            """, new { inquiry.HostelId, inquiry.StudentId, inquiry.StudentName, inquiry.Message, ownerId }, tx);
        await tx.CommitAsync();
        return new(id, ownerId);
    }

    public async Task<string?> ReplyAsync(int id, string senderId, bool owner, string body, Guid clientId)
    {
        using var conn = connections.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var recipient = await conn.QuerySingleOrDefaultAsync<string>("""
            SELECT CASE WHEN @owner=1 THEN i.StudentId ELSE h.OwnerId END
            FROM Inquiries i JOIN Hostels h WITH (HOLDLOCK) ON h.Id=i.HostelId
            WHERE i.Id=@id AND h.IsArchived=0 AND
                ((@owner=1 AND h.OwnerId=@senderId) OR (@owner=0 AND i.StudentId=@senderId))
            """, new { id, senderId, owner }, tx);
        if (recipient == null || recipient == senderId) return null;

        // A retry after a lost acknowledgement must not post the same message twice.
        var saved = await conn.ExecuteScalarAsync<bool>("""
            IF NOT EXISTS (SELECT 1 FROM ChatMessages WITH (UPDLOCK,HOLDLOCK)
                           WHERE SenderId=@senderId AND ClientId=@clientId)
                INSERT INTO ChatMessages (InquiryId,SenderId,RecipientId,Body,ClientId)
                VALUES (@id,@senderId,@recipient,@body,@clientId);
            SELECT COUNT(*) FROM ChatMessages
            WHERE SenderId=@senderId AND ClientId=@clientId AND InquiryId=@id AND Body=@body;
            """, new { id, senderId, recipient, body, clientId }, tx);
        await tx.CommitAsync();
        return saved ? recipient : null;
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
