using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using SecureChat.Api.Services;

namespace SecureChat.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class FilesController : ControllerBase
{
    private readonly IFileService _files;

    public FilesController(IFileService files)
    {
        _files = files;
    }

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [EndpointSummary("Upload a fallback file")]
    [EndpointDescription("Stores a file in S3-compatible storage, creates a file message, and emails offline participants.")]
    [RequestSizeLimit(524_288_000)] // 500 MB
    public async Task<IActionResult> Upload(
        [FromForm] Guid conversationId,
        IFormFile file,
        [FromForm] int? ttlMinutes,
        CancellationToken ct)
    {
        int userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _files.UploadFallbackFileAsync(userId, conversationId, file, ttlMinutes, ct);

        return result.Status switch
        {
            FileActionStatus.Success => Ok(result.Message),
            FileActionStatus.InvalidInput => BadRequest(new { message = result.ErrorMessage }),
            FileActionStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { message = result.ErrorMessage }),
            _ => StatusCode(500)
        };
    }

    [HttpGet("{fileId:guid}/download")]
    [EndpointSummary("Download a fallback file")]
    [EndpointDescription("Downloads a stored file if the requester participates in its conversation and the file has not expired.")]
    public async Task<IActionResult> Download(Guid fileId, CancellationToken ct)
    {
        int userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _files.DownloadFileAsync(userId, fileId, ct);

        if (result.Status == FileActionStatus.RateLimited)
        {
            if (result.RetryAfterSeconds.HasValue)
                Response.Headers["Retry-After"] = result.RetryAfterSeconds.Value.ToString();

            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                message = result.ErrorMessage,
                retryAfterSeconds = result.RetryAfterSeconds
            });
        }

        return result.Status switch
        {
            FileActionStatus.Success => File(result.Stream!, result.ContentType!, result.FileName, enableRangeProcessing: true),
            FileActionStatus.NotFound => NotFound(new { message = result.ErrorMessage }),
            FileActionStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { message = result.ErrorMessage }),
            FileActionStatus.Expired => StatusCode(StatusCodes.Status410Gone, new { message = result.ErrorMessage }),
            _ => StatusCode(500)
        };
    }
}