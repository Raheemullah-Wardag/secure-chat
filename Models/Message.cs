using System.ComponentModel.DataAnnotations;

namespace SecureChat.Api.Models;

public enum MessageType
{
    Text = 0,
    File = 1 // Ready for Module 3 (WebRTC) & Module 4 (S3 fallback)
}

public class Message
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }
    public Conversation Conversation { get; set; } = null!;

    public Guid SenderId { get; set; }
    public User Sender { get; set; } = null!;

    [Required, MaxLength(2000)]
    public string Content { get; set; } = string.Empty;

    public MessageType Type { get; set; } = MessageType.Text;

    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
}