using Dapper;
using RoomIQ.Data;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public class HostelRepository(SqlConnectionFactory connections) : IHostelRepository
{
    private const string Columns = "Id,Name,Area,Gender,Price,Facilities,OwnerName,OwnerId,ImageUrl,Address,Description,AvailableBeds," +
        "(SELECT COUNT(*) FROM HostelPhotos p WHERE p.HostelId=Hostels.Id) AS PhotoCount";

    public async Task<IEnumerable<string>> GetAreasAsync()
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<string>("SELECT DISTINCT Area FROM Hostels WHERE IsArchived=0 ORDER BY Area");
    }

    public async Task<byte[]?> GetPhotoAsync(int id, int position)
    {
        using var conn = connections.Create();
        return await conn.QuerySingleOrDefaultAsync<byte[]>("""
            SELECT p.Content FROM HostelPhotos p JOIN Hostels h ON h.Id=p.HostelId
            WHERE p.HostelId=@id AND p.Position=@position AND h.IsArchived=0
            """, new { id, position });
    }

    public async Task<IEnumerable<Hostel>> GetLatestAsync()
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<Hostel>("SELECT TOP 3 " + Columns + " FROM Hostels WHERE IsArchived=0 ORDER BY Id DESC");
    }

    public async Task<IEnumerable<Hostel>> GetAllAsync()
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<Hostel>("SELECT " + Columns + " FROM Hostels WHERE IsArchived=0 ORDER BY Id DESC");
    }

    public async Task<IEnumerable<Hostel>> GetByOwnerAsync(string ownerId)
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<Hostel>(
            "SELECT " + Columns + " FROM Hostels WHERE IsArchived=0 AND OwnerId = @OwnerId ORDER BY Id DESC",
            new { OwnerId = ownerId });
    }

    public async Task<Hostel?> GetByIdAsync(int id)
    {
        using var conn = connections.Create();
        return await conn.QueryFirstOrDefaultAsync<Hostel>(
            "SELECT " + Columns + " FROM Hostels WHERE IsArchived=0 AND Id = @Id", new { Id = id });
    }

    public async Task<IEnumerable<Hostel>> GetRelatedAsync(string area, int excludeId)
    {
        using var conn = connections.Create();
        var sql = "SELECT TOP 3 " + Columns + @" FROM Hostels
                    WHERE IsArchived=0 AND Id <> @ExcludeId
                    ORDER BY CASE WHEN Area = @Area THEN 0 ELSE 1 END, Id DESC";
        return await conn.QueryAsync<Hostel>(sql, new { Area = area, ExcludeId = excludeId });
    }

    public async Task<IEnumerable<Hostel>> FilterAsync(string? search, string? area, string? gender, int? maxPrice)
    {
        using var conn = connections.Create();
        var sql = "SELECT " + Columns + " FROM Hostels WHERE IsArchived=0";
        var parameters = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(search))
        {
            sql += " AND (Name LIKE @Search OR Area LIKE @Search OR Address LIKE @Search OR Facilities LIKE @Search OR Description LIKE @Search)";
            var term = search.Trim().Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
            parameters.Add("Search", $"%{term}%");
        }

        if (!string.IsNullOrEmpty(area) && area != "All")
        {
            sql += " AND Area = @Area";
            parameters.Add("Area", area);
        }

        if (!string.IsNullOrEmpty(gender) && gender != "All")
        {
            sql += " AND Gender = @Gender";
            parameters.Add("Gender", gender);
        }

        if (maxPrice.HasValue && maxPrice.Value > 0)
        {
            sql += " AND Price <= @MaxPrice";
            parameters.Add("MaxPrice", maxPrice.Value);
        }

        sql += " ORDER BY Id DESC";
        return await conn.QueryAsync<Hostel>(sql, parameters);
    }

    public async Task<int> AddAsync(Hostel hostel, IReadOnlyList<byte[]> photos)
    {
        if (string.IsNullOrWhiteSpace(hostel.Address))
            hostel.Address = $"{hostel.Area}, Lahore";

        if (string.IsNullOrWhiteSpace(hostel.Description))
            hostel.Description = "Student hostel with essential facilities. Contact the owner for current availability.";

        using var conn = connections.Create();
        var sql = @"INSERT INTO Hostels (Name, Area, Gender, Price, Facilities, OwnerName, OwnerId, ImageUrl, Address, Description, AvailableBeds, OwnerEmail)
                    VALUES (@Name, @Area, @Gender, @Price, @Facilities, @OwnerName, @OwnerId, @ImageUrl, @Address, @Description, @AvailableBeds, @OwnerEmail);
                    SELECT CAST(SCOPE_IDENTITY() as int);";

        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var id = await conn.ExecuteScalarAsync<int>(sql, hostel, tx);
        for (int position = 0; position < photos.Count; position++)
        {
            await conn.ExecuteAsync("""
                INSERT INTO HostelPhotos (HostelId,Position,Content) VALUES (@id,@position,@data)
                """, new { id, position, data = photos[position] }, tx);
        }
        await conn.ExecuteAsync("""
            INSERT INTO Notifications(UserId,Title,IsRead) VALUES (@OwnerId, N'Hostel listed successfully · ' + @Name,1)
            """, hostel, tx);
        await tx.CommitAsync();
        return id;
    }

    public async Task<bool> DeleteAsync(int id, string ownerId)
    {
        using var conn = connections.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var args = new { Id = id, OwnerId = ownerId };
        var deleted = await conn.ExecuteScalarAsync<int>("""
            IF EXISTS (SELECT 1 FROM Hostels WITH (XLOCK,HOLDLOCK) WHERE Id=@Id AND OwnerId=@OwnerId AND IsArchived=0)
            BEGIN
                DELETE FROM SavedHostels WHERE HostelId=@Id;
                -- Keep both participants' history and close the thread for new messages.
                UPDATE Hostels SET IsArchived=1 WHERE Id=@Id AND OwnerId=@OwnerId;
                SELECT 1;
            END
            ELSE SELECT 0;
            """, args, tx);
        await tx.CommitAsync();
        return deleted == 1;
    }
}
