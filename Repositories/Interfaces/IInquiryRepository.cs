using RoomIQ.Models;

namespace RoomIQ.Repositories.Interfaces;

public interface IInquiryRepository
{
    Task<List<Inquiry>> GetThreadsAsync(string userId, bool owner);
    Task<List<ChatMessage>> GetHistoryAsync(int id, string userId, int take);
    Task<ThreadCreated?> AddAsync(Inquiry inquiry);
    Task<string?> ReplyAsync(int id, string senderId, bool owner, string body, Guid clientId);
    Task<bool> ReadAsync(int id, string userId, int through);
}
