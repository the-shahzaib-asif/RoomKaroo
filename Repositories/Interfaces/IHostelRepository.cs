using RoomIQ.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RoomIQ.Repositories.Interfaces
{
    public interface IHostelRepository
    {
        Task<IEnumerable<Hostel>> GetAllAsync();
        Task<IEnumerable<Hostel>> GetLatestAsync();
        Task<IEnumerable<Hostel>> GetByOwnerAsync(string ownerId);
        Task<Hostel?> GetByIdAsync(int id);
        Task<IEnumerable<Hostel>> GetRelatedAsync(string area, int excludeId);
        Task<IEnumerable<Hostel>> FilterAsync(string? search, string? area, string? gender, int? maxPrice);
        Task<int> AddAsync(Hostel hostel);
        Task<bool> DeleteAsync(int id, string ownerId);
    }
}
