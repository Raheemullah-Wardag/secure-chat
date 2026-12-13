using Microsoft.EntityFrameworkCore;
using SecureChat.Api.Data;
using SecureChat.Api.Services.Storage;

namespace SecureChat.Api.Workers;

public class ExpiryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IStorageClient _storage;
    private readonly ILogger<ExpiryWorker> _logger;
    private readonly TimeSpan _interval;

    public ExpiryWorker(
        IServiceScopeFactory scopeFactory,
        IStorageClient storage,
        IConfiguration config,
        ILogger<ExpiryWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _storage = storage;
        _logger = logger;
        int seconds = int.TryParse(config["Storage:ExpiryCheckIntervalSeconds"], out int s) ? s : 30;
        _interval = TimeSpan.FromSeconds(Math.Max(5, seconds));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ExpiryWorker started. Checking expired files every {Seconds}s.", _interval.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PurgeExpiredFilesAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error during TTL expiry purge.");
            }

            await Task.Delay(_interval, stoppingToken);
        }
    }

    private async Task PurgeExpiredFilesAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        DateTime now = DateTime.UtcNow;
        var expiredFiles = await db.StoredFiles
            .Where(f => !f.IsExpired && f.ExpiresAtUtc <= now)
            .ToListAsync(ct);

        if (expiredFiles.Count == 0) return;

        foreach (var file in expiredFiles)
        {
            try
            {
                await _storage.DeleteAsync(file.ObjectKey, ct);
                file.IsExpired = true;
                _logger.LogInformation("Purged expired file {FileId} ({FileName})", file.Id, file.FileName);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete S3 object {ObjectKey}; will retry next cycle.", file.ObjectKey);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}