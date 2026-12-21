using RoomIQ.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RoomIQ.Repositories.Interfaces
{
    public interface IInquiryRepository
    {
        Task<IEnumerable<Inquiry>> GetByOwnerAsync(string ownerEmail);
        Task<IEnumerable<Inquiry>> GetByPhoneAsync(string phone);
        Task<int> AddAsync(Inquiry inquiry);
    }
}
