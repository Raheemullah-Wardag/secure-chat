using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace SecureChat.Api.Services.Email;

public class MailKitEmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<MailKitEmailService> _logger;

    public MailKitEmailService(IConfiguration config, ILogger<MailKitEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task SendOfflineNotificationAsync(
        string toEmail,
        string recipientName,
        string senderName,
        string preview,
        bool isFile)
    {
        try
        {
            var section = _config.GetSection("Email");
            string host = section["SmtpHost"] ?? "localhost";
            int port = int.TryParse(section["SmtpPort"], out int p) ? p : 1025;
            string fromAddress = section["FromAddress"] ?? "noreply@securechat.local";
            string fromName = section["FromName"] ?? "SecureChat";
            string? username = section["Username"];
            string password = section["Password"] ?? string.Empty;

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(fromName, fromAddress));
            message.To.Add(new MailboxAddress(recipientName, toEmail));
            message.Subject = isFile
                ? $"[SecureChat] {senderName} sent you a file while you were offline"
                : $"[SecureChat] New message from {senderName}";

            message.Body = new TextPart("plain")
            {
                Text = $"Hi {recipientName},\n\n" +
                       $"{senderName} sent you {(isFile ? "a fallback file" : "a message")} while you were offline:\n\n" +
                       $"\"{preview}\"\n\n" +
                       $"Log in to SecureChat to view or download it."
            };

            using var smtp = new SmtpClient();
            var socketOptions = string.IsNullOrWhiteSpace(username)
                ? SecureSocketOptions.None // Local Mailpit
                : SecureSocketOptions.StartTlsWhenAvailable;

            await smtp.ConnectAsync(host, port, socketOptions);

            if (!string.IsNullOrWhiteSpace(username))
            {
                await smtp.AuthenticateAsync(username, password);
            }

            await smtp.SendAsync(message);
            await smtp.DisconnectAsync(true);
        }
        catch (Exception ex)
        {
            // Email failure must never break chat/file delivery
            _logger.LogWarning(ex, "Failed to send offline email notification to {Email}", toEmail);
        }
    }
}