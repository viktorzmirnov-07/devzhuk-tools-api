using DevZhuk.API.PlanningPoker;
using DevZhuk.API.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DevZhuk.API.Controllers;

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
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        if (!access.IsAuthorized(Request.Headers.Authorization.ToString())) return RequirePassword();
        var metrics = await rooms.GetMetrics(cancellationToken);
        return Content($$"""
            <!doctype html>
            <html lang="en">
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Planning Poker metrics</title>
            <style>
              :root { color-scheme: dark; font: 16px system-ui; background: #111214; color: #edf0f3; }
              main { max-width: 960px; margin: 40px auto; padding: 0 20px; }
              dl { display: grid; grid-template-columns: repeat(auto-fit, minmax(140px, 1fr)); gap: 12px; }
              dl > div { padding: 16px; border: 1px solid #30343a; background: #191b1e; border-radius: 8px; }
              dt, p { color: #9ba3ad; }
              dd { font-size: 28px; margin: 8px 0 0; font-variant-numeric: tabular-nums; }
              a { color: #d2d9e2; }
            </style>
            <main>
              <h1>Planning Poker metrics</h1>
              <dl>
                <div><dt>Rooms created</dt><dd>{{metrics.RoomsCreated:N0}}</dd></div>
                <div><dt>Active rooms</dt><dd>{{metrics.ActiveRooms:N0}}</dd></div>
                <div><dt>Unique users</dt><dd>{{metrics.UniqueUsers:N0}}</dd></div>
                <div><dt>Player sessions</dt><dd>{{metrics.PlayerSessions:N0}}</dd></div>
                <div><dt>Rounds revealed</dt><dd>{{metrics.RoundsRevealed:N0}}</dd></div>
                <div><dt>Votes revealed</dt><dd>{{metrics.VotesRevealed:N0}}</dd></div>
              </dl>
              <p>Unique users are counted per participating browser profile.</p>
              <a href="">Refresh metrics</a>
            </main>
            </html>
            """, "text/html; charset=utf-8");
    }

    private IActionResult RequirePassword()
    {
        Response.Headers.WWWAuthenticate = "Basic realm=\"DevZhuk metrics\", charset=\"UTF-8\"";
        return Unauthorized();
    }
}
