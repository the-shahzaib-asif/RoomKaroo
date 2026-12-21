using Dapper;
using RoomIQ.Data;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public class RoommateRepository(SqlConnectionFactory connections) : IRoommateRepository
{
    public async Task<IEnumerable<RoommatePost>> GetAllAsync()
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<RoommatePost>("""
            SELECT Id, StudentName, University, Area, Gender, Budget, Preferences, StudentId
            FROM Roommates ORDER BY Id DESC
            """);
    }

    public async Task<bool> DeleteAsync(int id, string studentId)
    {
        using var conn = connections.Create();
        return await conn.ExecuteAsync("DELETE FROM Roommates WHERE Id=@id AND StudentId=@studentId",
            new { id, studentId }) == 1;
    }

    public async Task<int> AddAsync(RoommatePost post)
    {
        using var conn = connections.Create();
        var sql = @"INSERT INTO Roommates (StudentName, University, Area, Gender, Budget, Preferences, StudentId)
                    VALUES (@StudentName, @University, @Area, @Gender, @Budget, @Preferences, @StudentId);
                    SELECT CAST(SCOPE_IDENTITY() as int);";

        return await conn.ExecuteScalarAsync<int>(sql, post);
    }
}
