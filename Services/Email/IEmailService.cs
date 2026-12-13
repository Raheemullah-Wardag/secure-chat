namespace SecureChat.Api.Services.Email;

public interface IEmailService
{
    Task SendOfflineNotificationAsync(
        string toEmail,
        string recipientName,
        string senderName,
        string preview,
        bool isFile);
}