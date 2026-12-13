using System.ComponentModel.DataAnnotations;

namespace SecureChat.Api.Models;

public enum MessageType
{
    Text = 0,
    File = 1
}

public class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public int SenderId { get; set; }
    public User Sender { get; set; } = null!;

    [Required, MaxLength(2000)]
    public string Content { get; set; } = string.Empty;

    public MessageType Type { get; set; } = MessageType.Text;

    // Optional metadata for File messages (Module 3 P2P & Module 4 Fallback)
    [MaxLength(255)]
    public string? FileName { get; set; }
    public long? FileSizeBytes { get; set; }
    [MaxLength(120)]
    public string? ContentType { get; set; }
    public Guid? StoredFileId { get; set; }
    public DateTime? FileExpiresAtUtc { get; set; }
    public Guid? TransferId { get; set; }

    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
}