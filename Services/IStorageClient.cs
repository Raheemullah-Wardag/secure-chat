namespace SecureChat.Api.Services.Storage;

public interface IStorageClient
{
    Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default);
    Task<(Stream Stream, string ContentType)> DownloadAsync(string objectKey, CancellationToken ct = default);
    Task DeleteAsync(string objectKey, CancellationToken ct = default);
}