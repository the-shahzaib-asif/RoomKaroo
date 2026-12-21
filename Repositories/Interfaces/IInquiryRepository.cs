using RoomIQ.Models;

namespace RoomIQ.Repositories.Interfaces;

public interface IInquiryRepository
{
    Task<IEnumerable<Inquiry>> GetByOwnerAsync(string ownerId);
    Task<IEnumerable<Inquiry>> GetByStudentAsync(string studentId);
    Task<string?> AddAsync(Inquiry inquiry);
}
