using SecureChat.Api.DTOs;

namespace SecureChat.Api.Services;

public enum FileActionStatus
{
    Success,
    Forbidden,
    NotFound,
    Expired,
    InvalidInput,
    RateLimited
}

public record FileUploadResult(
    FileActionStatus Status,
    MessageDto? Message = null,
    string? ErrorMessage = null
);

public record FileDownloadResult(
    FileActionStatus Status,
    Stream? Stream = null,
    string? ContentType = null,
    string? FileName = null,
    string? ErrorMessage = null,
    double? RetryAfterSeconds = null
);

public interface IFileService
{
    Task<FileUploadResult> UploadFallbackFileAsync(
        int uploaderId,
        Guid conversationId,
        IFormFile file,
        int? ttlMinutes = null,
        CancellationToken ct = default);

    Task<FileDownloadResult> DownloadFileAsync(
        int requesterId,
        Guid fileId,
        CancellationToken ct = default);
}