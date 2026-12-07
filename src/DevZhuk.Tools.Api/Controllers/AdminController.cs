using DevZhuk.Tools.Application.PlanningPoker;
using DevZhuk.Tools.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DevZhuk.Tools.Api.Controllers;

[ApiController]
[EnableRateLimiting("Admin")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AdminController(PokerRooms rooms, AdminAccess access) : ControllerBase
{
    [HttpGet("/api/admin/metrics")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (!access.IsAuthorized(Request.Headers.Authorization.ToString())) return RequirePassword();
        return Ok(await rooms.GetMetrics(cancellationToken));
    }

    [HttpGet("/admin")]
    [HttpGet("/api/admin")]
    public IActionResult Dashboard() => Redirect("https://devzhuk.com/dashboard");

    private IActionResult RequirePassword()
    {
        Response.Headers.WWWAuthenticate = "Basic realm=\"DevZhuk metrics\", charset=\"UTF-8\"";
        return Unauthorized();
    }
}
