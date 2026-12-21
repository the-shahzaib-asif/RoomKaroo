using RoomIQ.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RoomIQ.Repositories.Interfaces
{
    public interface IRoommateRepository
    {
        Task<IEnumerable<RoommatePost>> GetAllAsync(string studentId);
        Task<bool> DeleteAsync(int id, string studentId);
        Task<int> AddAsync(RoommatePost post);
    }
}
