using Microsoft.AspNetCore.Identity;

namespace RoomIQ.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; } = string.Empty;
        // Legacy SQL columns remain non-null. Permissions come exclusively from Identity roles.
        [System.Text.Json.Serialization.JsonIgnore]
        public string UserRole { get; private set; } = string.Empty;

        [System.Text.Json.Serialization.JsonIgnore]
        public string WhatsAppNumber { get; private set; } = string.Empty;
    }
}
