using DevZhuk.Tools.Api.PlanningPoker;
using DevZhuk.Tools.Application.PlanningPoker;
using DevZhuk.Tools.Domain.PlanningPoker;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DevZhuk.Tools.Api.Controllers;

[ApiController]
[Route("api/poker/rooms/{code}/arcade")]
[EnableCors("Frontend")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[RequestSizeLimit(1024)]
public sealed class ArcadeController(PokerRooms rooms, PokerVisitor visitors, IArcadeStore store) : ControllerBase
{
    [HttpGet("{game}")]
    public Task<IActionResult> Board(string code, string game) => Member(code, async (visitor, ct) =>
        !Arcade.ValidGame(game) ? BadRequest(new { message = "Unknown arcade game." }) :
            Ok(await store.Read(visitor, game, ct)));

    [HttpPut("score")]
    [RequestSizeLimit(34000)]
    public Task<IActionResult> Save(string code, RunRequest run) => Member(code, async (visitor, ct) =>
    {
        if (run.Score <= 0 || SoloReplay.Score(run.Game, run.Seed, run.Moves) != run.Score)
            return BadRequest(new { message = "The game could not verify this score." });
        return Changed(await store.SaveBest(visitor, run.Key, run.Game, run.Score, ct));
    });

    [HttpPut("visibility")]
    public Task<IActionResult> Publish(string code, VisibilityRequest request) => Member(code, async (visitor, ct) =>
    {
        var alias = request.Alias?.Trim();
        if (alias is not null && !Arcade.ValidAlias(alias))
            return BadRequest(new { message = "Use 2–24 letters, numbers, spaces, dots, underscores or hyphens." });
        return Changed(await store.Publish(visitor, request.Key, alias, ct));
    });

    [HttpPost("code")]
    [EnableRateLimiting("ArcadeRecovery")]
    public Task<IActionResult> CreateCode(string code, CodeRequest request) => Member(code, async (visitor, ct) =>
    {
        var secret = Arcade.GenerateCode();
        var result = await store.SetCode(visitor, request.Key, Arcade.CodeHash(secret)!, ct);
        return result == ArcadeChange.Saved ? Ok(new { code = secret }) : Changed(result);
    });

    [HttpPut("restore")]
    [EnableRateLimiting("ArcadeRecovery")]
    public Task<IActionResult> Restore(string code, RestoreRequest request) => Member(code, async (visitor, ct) =>
        Arcade.CodeHash(request.Code) is { } hash
            ? Changed(await store.Restore(visitor, request.Key, hash, ct))
            : Changed(ArcadeChange.InvalidCode));

    private async Task<IActionResult> Member(string code, Func<Guid, CancellationToken, Task<IActionResult>> action)
    {
        var ct = HttpContext.RequestAborted;
        var visitor = visitors.GetOrCreate(HttpContext);
        var authorization = Request.Headers.Authorization.ToString();
        var seated = await rooms.Access(code, room => room?.FindPlayer(authorization)?.VisitorId == visitor, ct);
        if (!seated) return Unauthorized(new { message = "Rejoin the room in this browser to access your arcade record." });
        return await action(visitor, ct);
    }

    private IActionResult Changed(ArcadeChange result) => result switch
    {
        ArcadeChange.Saved => NoContent(),
        ArcadeChange.AliasTaken => Conflict(new { message = "That alias is taken. Try another." }),
        ArcadeChange.InvalidCode => BadRequest(new { message = "Check your private code and try again." }),
        ArcadeChange.NeedsBackup => Conflict(new { message = "Save a private code for this profile before switching." }),
        _ => Conflict(new { message = "Your arcade profile changed. Refresh the leaderboard and try again." })
    };

    public sealed record RunRequest(string Key, string Game, uint Seed, string Moves, int Score);
    public sealed record VisibilityRequest(string Key, string? Alias);
    public sealed record CodeRequest(string Key);
    public sealed record RestoreRequest(string Key, string Code);
}
