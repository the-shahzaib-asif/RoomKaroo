using Dapper;
using RoomIQ.Data;
using RoomIQ.Models;

namespace RoomIQ.Repositories;

public sealed class ActivityRepository(SqlConnectionFactory connections)
{
    public async Task<ActivitySummary> GetAsync(string userId)
    {
        using var conn = connections.Create();
        using var rows = await conn.QueryMultipleAsync("""
            SELECT COUNT(*) FROM ChatMessages WHERE RecipientId=@userId AND IsRead=0;
            SELECT COUNT(*) FROM Notifications WHERE UserId=@userId AND IsRead=0;
            SELECT TOP 20 Id,Title,InquiryId,CreatedAt,IsRead,ReviewKind,ReviewId
            FROM Notifications WHERE UserId=@userId ORDER BY Id DESC;
            """, new { userId });
        return new(await rows.ReadSingleAsync<int>(), await rows.ReadSingleAsync<int>(),
            (await rows.ReadAsync<Notice>()).AsList());
    }

    public async Task MarkOneReadAsync(string userId, int id)
    {
        using var conn = connections.Create();
        await conn.ExecuteAsync("""
            UPDATE Notifications SET IsRead=1 WHERE UserId=@userId AND Id=@id AND IsRead=0
            """, new { userId, id });
    }

    public async Task MarkReadAsync(string userId, int through)
    {
        using var conn = connections.Create();
        await conn.ExecuteAsync("""
            UPDATE Notifications SET IsRead=1 WHERE UserId=@userId AND Id<=@through AND IsRead=0
            """, new { userId, through });
    }
}
