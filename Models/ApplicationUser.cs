using Microsoft.AspNetCore.Identity;

namespace RoomIQ.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; } = string.Empty;
        public string UserRole { get; set; } = "Finder"; // Finder or Lister
        // Retained only for the existing, non-null Identity column. Never bind it to forms.
        [System.Text.Json.Serialization.JsonIgnore]
        public string WhatsAppNumber { get; private set; } = string.Empty;
    }
}
