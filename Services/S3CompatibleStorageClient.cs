using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;

namespace SecureChat.Api.Services.Storage;

public class S3CompatibleStorageClient : IStorageClient, IDisposable
{
    private readonly IAmazonS3 _s3;
    private readonly string _bucketName;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);
    private bool _bucketVerified;

    public S3CompatibleStorageClient(IConfiguration config)
    {
        var section = config.GetSection("Storage");
        string serviceUrl = section["ServiceUrl"] ?? "http://localhost:9000";
        string accessKey = section["AccessKey"] ?? "minioadmin";
        string secretKey = section["SecretKey"] ?? "minioadmin123";
        _bucketName = section["BucketName"] ?? "securechat-files";

        var s3Config = new AmazonS3Config
        {
            ServiceURL = serviceUrl,
            ForcePathStyle = true, // Required for SeaweedFS / MinIO / Local S3
            UseHttp = serviceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        };

        _s3 = new AmazonS3Client(accessKey, secretKey, s3Config);
    }

    public async Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        var request = new PutObjectRequest
        {
            BucketName = _bucketName,
            Key = objectKey,
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false
        };

        await _s3.PutObjectAsync(request, ct);
    }

    public async Task<(Stream Stream, string ContentType)> DownloadAsync(string objectKey, CancellationToken ct = default)
    {
        var response = await _s3.GetObjectAsync(_bucketName, objectKey, ct);
        return (response.ResponseStream, response.Headers.ContentType ?? "application/octet-stream");
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);
        await _s3.DeleteObjectAsync(_bucketName, objectKey, ct);
    }

    private async Task EnsureBucketExistsAsync(CancellationToken ct)
    {
        if (_bucketVerified) return;

        await _bucketLock.WaitAsync(ct);
        try
        {
            if (_bucketVerified) return;
            bool exists = await AmazonS3Util.DoesS3BucketExistV2Async(_s3, _bucketName);
            if (!exists)
            {
                await _s3.PutBucketAsync(new PutBucketRequest { BucketName = _bucketName }, ct);
            }
            _bucketVerified = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }

    public void Dispose() => _s3.Dispose();
}