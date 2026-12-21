using Dapper;
using Microsoft.Data.SqlClient;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public class SavedHostelRepository(IConfiguration config) : ISavedHostelRepository
{
    private readonly string connection = config.GetConnectionString("DefaultConnection")!;

    public async Task<IEnumerable<int>> GetSavedIdsByUserAsync(string userId)
    {
        using var conn = new SqlConnection(connection);
        return await conn.QueryAsync<int>("""
            SELECT DISTINCT s.HostelId FROM SavedHostels s JOIN Hostels h ON h.Id=s.HostelId
            WHERE s.UserId=@userId
            """, new { userId });
    }

    public async Task<bool?> ToggleSaveAsync(string userId, string email, int hostelId)
    {
        using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var saved = await conn.ExecuteScalarAsync<bool?>("""
            IF NOT EXISTS (SELECT 1 FROM Hostels WITH (HOLDLOCK) WHERE Id=@hostelId)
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
