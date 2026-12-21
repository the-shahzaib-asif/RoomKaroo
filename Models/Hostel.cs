namespace RoomIQ.Models
{
    public class Hostel
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Area { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public int Price { get; set; }
        public string Facilities { get; set; } = string.Empty;
        public string OwnerName { get; set; } = string.Empty;
        public string? OwnerId { get; set; }
        public string ReviewStatus { get; set; } = "";
        public string? ReviewNote { get; set; }
        public int ReviewVersion { get; set; }
        public int PhotoCount { get; set; }
        public string ImageUrl { get; set; } = string.Empty;
        public bool HasPhotos => PhotoCount > 0 || (!string.IsNullOrWhiteSpace(ImageUrl) &&
            !ImageUrl.StartsWith("https://images.unsplash.com/photo-1555854877-bab0e564b8d5", StringComparison.OrdinalIgnoreCase));
        public string Address { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int AvailableBeds { get; set; } = 2;
        public string OwnerEmail { get; set; } = string.Empty;
    }
}
