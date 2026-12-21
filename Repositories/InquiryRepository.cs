using Dapper;
using Microsoft.Data.SqlClient;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public class InquiryRepository(IConfiguration config) : IInquiryRepository
{
    private readonly string connection = config.GetConnectionString("DefaultConnection")!;
    private const string Select = """
        SELECT i.Id, i.HostelId, h.Name AS HostelName, h.OwnerName, i.StudentName, i.Message, i.CreatedAt
        FROM Inquiries i JOIN Hostels h ON i.HostelId = h.Id
        """;

    public async Task<IEnumerable<Inquiry>> GetByOwnerAsync(string ownerId)
    {
        using var conn = new SqlConnection(connection);
        return await conn.QueryAsync<Inquiry>(Select + " WHERE h.OwnerId=@ownerId ORDER BY i.Id DESC", new { ownerId });
    }

    public async Task<IEnumerable<Inquiry>> GetByStudentAsync(string studentId)
    {
        using var conn = new SqlConnection(connection);
        return await conn.QueryAsync<Inquiry>(Select + " WHERE i.StudentId=@studentId ORDER BY i.Id DESC", new { studentId });
    }

    public async Task<string?> AddAsync(Inquiry inquiry)
    {
        using var conn = new SqlConnection(connection);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ownerId = await conn.QuerySingleOrDefaultAsync<string>(
            "SELECT OwnerId FROM Hostels WITH (HOLDLOCK) WHERE Id=@HostelId", inquiry, tx);
        if (ownerId == null) return null;
        await conn.ExecuteAsync("""
            INSERT INTO Inquiries (HostelId,StudentId,StudentName,Message,CreatedAt)
            VALUES (@HostelId,@StudentId,@StudentName,@Message,GETDATE())
            """, inquiry, tx);
        await tx.CommitAsync();
        return ownerId;
    }
}
