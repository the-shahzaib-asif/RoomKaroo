namespace RoomIQ.Repositories.Interfaces;

public interface ISavedHostelRepository
{
    Task<IEnumerable<int>> GetSavedIdsByUserAsync(string userId);
    Task<bool?> ToggleSaveAsync(string userId, string email, int hostelId);
}
