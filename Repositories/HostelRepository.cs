using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RoomIQ.Models;
using RoomIQ.Repositories.Interfaces;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RoomIQ.Repositories
{
    public class HostelRepository : IHostelRepository
    {
        private readonly string _connectionString;

        public HostelRepository(IConfiguration config)
        {
            _connectionString = config.GetConnectionString("DefaultConnection")!;
        }

        public async Task<IEnumerable<Hostel>> GetAllAsync()
        {
            using var conn = new SqlConnection(_connectionString);
            return await conn.QueryAsync<Hostel>("SELECT * FROM Hostels ORDER BY Id DESC");
        }

        public async Task<IEnumerable<Hostel>> GetByOwnerAsync(string ownerId)
        {
            using var conn = new SqlConnection(_connectionString);
            return await conn.QueryAsync<Hostel>(
                "SELECT * FROM Hostels WHERE OwnerId = @OwnerId ORDER BY Id DESC",
                new { OwnerId = ownerId });
        }

        public async Task<Hostel?> GetByIdAsync(int id)
        {
            using var conn = new SqlConnection(_connectionString);
            return await conn.QueryFirstOrDefaultAsync<Hostel>(
                "SELECT * FROM Hostels WHERE Id = @Id", new { Id = id });
        }

        public async Task<IEnumerable<Hostel>> GetRelatedAsync(string area, int excludeId)
        {
            using var conn = new SqlConnection(_connectionString);
            var sql = @"SELECT TOP 3 * FROM Hostels
                        WHERE Id <> @ExcludeId
                        ORDER BY CASE WHEN Area = @Area THEN 0 ELSE 1 END, Id DESC";
            return await conn.QueryAsync<Hostel>(sql, new { Area = area, ExcludeId = excludeId });
        }

        public async Task<IEnumerable<Hostel>> FilterAsync(string? search, string? area, string? gender, int? maxPrice)
        {
            using var conn = new SqlConnection(_connectionString);
            var sql = "SELECT * FROM Hostels WHERE 1=1";
            var parameters = new DynamicParameters();

            if (!string.IsNullOrWhiteSpace(search))
            {
                sql += " AND (Name LIKE @Search OR Area LIKE @Search OR Address LIKE @Search OR Facilities LIKE @Search OR Description LIKE @Search)";
                parameters.Add("Search", $"%{search.Trim()}%");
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

        public async Task<int> AddAsync(Hostel hostel)
        {
            if (string.IsNullOrWhiteSpace(hostel.ImageUrl))
                hostel.ImageUrl = "https://images.unsplash.com/photo-1555854877-bab0e564b8d5?auto=format&fit=crop&w=800&q=80";

            if (string.IsNullOrWhiteSpace(hostel.Address))
                hostel.Address = $"{hostel.Area}, Lahore";

            if (string.IsNullOrWhiteSpace(hostel.Description))
                hostel.Description = "Student hostel with essential facilities. Contact the owner for current availability.";

            using var conn = new SqlConnection(_connectionString);
            var sql = @"INSERT INTO Hostels (Name, Area, Gender, Price, Facilities, OwnerName, OwnerId, ImageUrl, Address, Description, AvailableBeds, OwnerEmail)
                        VALUES (@Name, @Area, @Gender, @Price, @Facilities, @OwnerName, @OwnerId, @ImageUrl, @Address, @Description, @AvailableBeds, @OwnerEmail);
                        SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, hostel);
        }

        public async Task<bool> DeleteAsync(int id, string ownerId)
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            var args = new { Id = id, OwnerId = ownerId };
            var deleted = await conn.ExecuteScalarAsync<int>("""
                IF EXISTS (SELECT 1 FROM Hostels WITH (XLOCK,HOLDLOCK) WHERE Id=@Id AND OwnerId=@OwnerId)
                BEGIN
                    DELETE FROM SavedHostels WHERE HostelId=@Id;
                    DELETE FROM Inquiries WHERE HostelId=@Id;
                    DELETE FROM Hostels WHERE Id=@Id AND OwnerId=@OwnerId;
                    SELECT 1;
                END
                ELSE SELECT 0;
                """, args, tx);
            await tx.CommitAsync();
            return deleted == 1;
        }
    }
}
