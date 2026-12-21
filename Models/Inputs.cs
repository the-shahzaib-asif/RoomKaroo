using System.ComponentModel.DataAnnotations;

namespace RoomIQ.Models;

public class ListingInput
{
    [Required, MaxLength(150)] public string Name { get; set; } = "";
    [Required, MaxLength(100)] public string Area { get; set; } = "";
    [Required] public string Gender { get; set; } = "";
    [Range(1, int.MaxValue)] public int Price { get; set; }
    [MaxLength(300)] public string? Facilities { get; set; }
    public List<string> Amenities { get; set; } = [];
    public List<IFormFile> Photos { get; set; } = [];
    [MaxLength(250)] public string? Address { get; set; }
    [MaxLength(600)] public string? Description { get; set; }
    [Range(1, 10000)] public int AvailableBeds { get; set; }
}

public class RoommateInput
{
    [Required, MaxLength(120)] public string University { get; set; } = "";
    [Required, MaxLength(100)] public string Area { get; set; } = "";
    [Required] public string Gender { get; set; } = "";
    [Range(1, int.MaxValue)] public int Budget { get; set; }
    [Required, MaxLength(400)] public string Preferences { get; set; } = "";
}
