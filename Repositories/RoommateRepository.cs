using Dapper;
using RoomIQ.Data;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public class RoommateRepository(SqlConnectionFactory connections) : IRoommateRepository
{
    public async Task<IEnumerable<RoommatePost>> GetAllAsync(string studentId)
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<RoommatePost>("""
            SELECT Id, StudentName, University, Area, Gender, Budget, Preferences, StudentId,
                ReviewStatus, ReviewNote, ReviewVersion
            FROM Roommates WHERE IsArchived=0 AND StudentId IS NOT NULL
                AND (ReviewStatus='Approved' OR StudentId=@studentId)
            ORDER BY CASE WHEN StudentId=@studentId THEN 0 ELSE 1 END, Id DESC
            """, new { studentId });
    }

    public async Task<bool> DeleteAsync(int id, string studentId)
    {
        using var conn = connections.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var changed = await conn.ExecuteAsync("UPDATE Roommates SET IsArchived=1 WHERE Id=@id AND StudentId=@studentId AND IsArchived=0",
            new { id, studentId }, tx);
        if (changed != 1) return false;
        await ReviewRepository.UpdateQueueAsync(tx, "Roommate", id);
        await tx.CommitAsync();
        return true;
    }

    public async Task<int> AddAsync(RoommatePost post)
    {
        using var conn = connections.Create();
        var sql = @"INSERT INTO Roommates (StudentName, University, Area, Gender, Budget, Preferences, StudentId)
                    VALUES (@StudentName, @University, @Area, @Gender, @Budget, @Preferences, @StudentId);
                    SELECT CAST(SCOPE_IDENTITY() as int);";

        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var id = await conn.ExecuteScalarAsync<int>(sql, post, tx);
        await ReviewRepository.UpdateQueueAsync(tx, "Roommate", id, $"Roommate ad awaiting review · {post.StudentName}");
        await tx.CommitAsync();
        return id;
    }
}
