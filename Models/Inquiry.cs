using System;

namespace RoomIQ.Models
{
    public class Inquiry
    {
        public int Id { get; set; }
        public int? RoommateId { get; set; }
        public int? HostelId { get; set; }
        public string HostelName { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string? StudentId { get; set; }
        public string PartnerName { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public int Unread { get; set; }
        public bool IsClosed { get; set; }
        public bool Archived { get; set; }
        public bool Mine { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
