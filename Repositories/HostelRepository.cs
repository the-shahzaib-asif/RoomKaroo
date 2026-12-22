using Dapper;
using RoomIQ.Data;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;

namespace RoomIQ.Repositories;

public class HostelRepository(SqlConnectionFactory connections) : IHostelRepository
{
    internal const string Columns = "ReviewStatus,ReviewVersion,ReviewNote,Id,Name,Area,Gender,Price,Facilities,OwnerName,OwnerId,ImageUrl,Address,Description,AvailableBeds," +
        "(SELECT COUNT(*) FROM HostelPhotos p WHERE p.HostelId=Hostels.Id) AS PhotoCount";

    public async Task<IEnumerable<string>> GetAreasAsync()
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<string>("SELECT DISTINCT Area FROM Hostels WHERE IsArchived=0 AND ReviewStatus='Approved' ORDER BY Area");
    }

    public async Task<byte[]?> GetPhotoAsync(int id, int position, string? ownerId, bool admin)
    {
        using var conn = connections.Create();
        return await conn.QuerySingleOrDefaultAsync<byte[]>("""
            SELECT p.Content FROM HostelPhotos p JOIN Hostels h ON h.Id=p.HostelId
            WHERE p.HostelId=@id AND p.Position=@position AND h.IsArchived=0
                AND (@admin=1 OR h.OwnerId=@ownerId OR (@ownerId IS NULL AND h.ReviewStatus='Approved'))
            """, new { id, position, ownerId, admin });
    }

    public async Task<IEnumerable<Hostel>> GetLatestAsync()
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<Hostel>("SELECT TOP 3 " + Columns + " FROM Hostels WHERE IsArchived=0 AND ReviewStatus='Approved' ORDER BY Id DESC");
    }

    public async Task<IEnumerable<Hostel>> GetAllAsync()
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<Hostel>("SELECT " + Columns + " FROM Hostels WHERE IsArchived=0 AND ReviewStatus='Approved' ORDER BY Id DESC");
    }

    public async Task<IEnumerable<Hostel>> GetByOwnerAsync(string ownerId)
    {
        using var conn = connections.Create();
        return await conn.QueryAsync<Hostel>(
            "SELECT " + Columns + " FROM Hostels WHERE IsArchived=0 AND OwnerId = @OwnerId ORDER BY Id DESC",
            new { OwnerId = ownerId });
    }

    public async Task<Hostel?> GetByIdAsync(int id, string? ownerId, bool admin = false)
    {
        using var conn = connections.Create();
        return await conn.QueryFirstOrDefaultAsync<Hostel>(
            "SELECT " + Columns + " FROM Hostels WHERE IsArchived=0 AND Id = @id " +
            "AND (@admin=1 OR OwnerId=@ownerId OR (@ownerId IS NULL AND ReviewStatus='Approved'))", new { id, ownerId, admin });
    }

    public async Task<IEnumerable<Hostel>> GetRelatedAsync(string area, int excludeId)
    {
        using var conn = connections.Create();
        var sql = "SELECT TOP 3 " + Columns + @" FROM Hostels
                    WHERE IsArchived=0 AND ReviewStatus='Approved' AND Id <> @ExcludeId
                    ORDER BY CASE WHEN Area = @Area THEN 0 ELSE 1 END, Id DESC";
        return await conn.QueryAsync<Hostel>(sql, new { Area = area, ExcludeId = excludeId });
    }

    public async Task<IEnumerable<Hostel>> FilterAsync(string? search, string? area, string? gender, int? maxPrice)
    {
        using var conn = connections.Create();
        var sql = "SELECT " + Columns + " FROM Hostels WHERE IsArchived=0 AND ReviewStatus='Approved'";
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
        await InsertPhotosAsync(conn, tx, id, photos);
        await ReviewRepository.UpdateQueueAsync(tx, "Hostel", id, $"Hostel awaiting review · {hostel.Name}");
        await conn.ExecuteAsync("""
            INSERT INTO Notifications(UserId,Title,IsRead) VALUES (@OwnerId, N'Hostel submitted for review · ' + @Name,1)
            """, hostel, tx);
        await tx.CommitAsync();
        return id;
    }

    private static Task InsertPhotosAsync(System.Data.IDbConnection conn, System.Data.IDbTransaction tx,
        int id, IReadOnlyList<byte[]> photos) =>
        conn.ExecuteAsync("INSERT INTO HostelPhotos (HostelId,Position,Content) VALUES (@id,@position,@data)",
            photos.Select((data, position) => new { id, position, data }), tx);

    public async Task<bool> UpdateAsync(Hostel hostel, IReadOnlyList<byte[]> photos)
    {
        using var conn = connections.Create();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var changed = await conn.ExecuteAsync("""
            UPDATE Hostels SET ReviewStatus='Pending', ReviewVersion=ReviewVersion+1, ReviewNote=NULL,
                Name=@Name, Area=@Area, Gender=@Gender, Price=@Price,
                Facilities=@Facilities, Address=@Address, Description=@Description, AvailableBeds=@AvailableBeds,
                ImageUrl=CASE WHEN @replacePhotos=1 THEN N'' ELSE ImageUrl END
            WHERE Id=@Id AND OwnerId=@OwnerId AND IsArchived=0
            """, new {
                hostel.Id, hostel.OwnerId, hostel.Name, hostel.Area, hostel.Gender, hostel.Price,
                hostel.Facilities, hostel.Address, hostel.Description, hostel.AvailableBeds,
                replacePhotos = photos.Count > 0
            }, tx);
        if (changed != 1) return false;

        // Preserve the gallery on a details-only edit. A replacement commits with the listing.
        if (photos.Count > 0)
        {
            await conn.ExecuteAsync("DELETE FROM HostelPhotos WHERE HostelId=@Id", new { hostel.Id }, tx);
            await InsertPhotosAsync(conn, tx, hostel.Id, photos);
        }
        await ReviewRepository.UpdateQueueAsync(tx, "Hostel", hostel.Id, $"Updated hostel awaiting review · {hostel.Name}");
        await tx.CommitAsync();
        return true;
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
        if (deleted == 1) await ReviewRepository.UpdateQueueAsync(tx, "Hostel", id);
        await tx.CommitAsync();
        return deleted == 1;
    }
}
