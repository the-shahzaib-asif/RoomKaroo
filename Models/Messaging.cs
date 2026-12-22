namespace RoomIQ.Models;

public sealed record ChatMessage(int Id, string Body, DateTime CreatedAt, bool Mine);
public sealed record Inbox(List<Inquiry> Threads, Inquiry? Active, List<ChatMessage> Messages, bool HasOlder);
public sealed record ThreadCreated(int Id, string OwnerId);
public sealed record Notice(int Id, string Title, int? InquiryId, DateTime CreatedAt, bool IsRead, string? ReviewKind, int? ReviewId);
public sealed record ActivitySummary(int UnreadMessages, int UnreadNotices, List<Notice> Notices);
