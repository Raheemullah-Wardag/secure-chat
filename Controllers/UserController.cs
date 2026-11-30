using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureChat.Api.Data;
using SecureChat.Api.DTOs;

namespace SecureChat.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;

    public UsersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetOtherUsers()
    {
        Guid me = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var users = await _db.Users
            .Where(u => u.Id != me)
            .OrderBy(u => u.Username)
            .Select(u => new UserSummaryDto(u.Id, u.Username, u.Email))
            .ToListAsync();

        return Ok(users);
    }
}