using Dapper;
using RoomIQ.Data;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public class SavedHostelRepository(SqlConnectionFactory connections) : ISavedHostelRepository
{

    public async Task<IEnumerable<int>> GetSavedIdsByUserAsync(string userId)
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<int>("""
            SELECT DISTINCT s.HostelId FROM SavedHostels s JOIN Hostels h ON h.Id=s.HostelId
            WHERE h.IsArchived=0 AND h.ReviewStatus='Approved' AND s.UserId=@userId
            """, new { userId });
    }

    public async Task<bool?> ToggleSaveAsync(string userId, string email, int hostelId)
    {
        using var conn = connections.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var saved = await conn.ExecuteScalarAsync<bool?>("""
            IF NOT EXISTS (SELECT 1 FROM Hostels WITH (HOLDLOCK) WHERE Id=@hostelId AND IsArchived=0 AND ReviewStatus='Approved')
                SELECT CAST(NULL AS bit);
            ELSE IF EXISTS (SELECT 1 FROM SavedHostels WITH (UPDLOCK,HOLDLOCK)
                            WHERE UserId=@userId AND HostelId=@hostelId)
            BEGIN
                DELETE FROM SavedHostels WHERE UserId=@userId AND HostelId=@hostelId;
                SELECT CAST(0 AS bit);
            END
            ELSE
            BEGIN
                INSERT INTO SavedHostels (UserId,UserEmail,HostelId,SavedAt) VALUES (@userId,@email,@hostelId,GETDATE());
                SELECT CAST(1 AS bit);
            END
            """, new { userId, email, hostelId }, tx);
        await tx.CommitAsync();
        return saved;
    }
}
