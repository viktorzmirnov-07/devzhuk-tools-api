using DevZhuk.Tools.Application.PlanningPoker;
using DevZhuk.Tools.Domain.PlanningPoker;
using DevZhuk.Tools.Api.PlanningPoker;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DevZhuk.Tools.Api.Controllers;

[ApiController]
[Route("api/poker/rooms")]
[EnableCors("Frontend")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PokerController(PokerRooms rooms, PokerVisitor visitors, PokerOrigins origins) : ControllerBase
{
    private static readonly object NameError = new { message = "Enter a name between 1 and 40 characters." };
    private static readonly object AppearanceError = new { message = "Choose a valid character and appearance from the available options." };

    [HttpPost]
    [EnableRateLimiting("RoomEntry")]
    [RequestSizeLimit(8192)]
    public async Task<IActionResult> Create(CreateRoomRequest request)
    {
        var name = ValidName(request.Name);
        if (name is null) return BadRequest(NameError);
        if (request.Appearance?.IsValid() == false) return BadRequest(AppearanceError);

        var gameName = request.GameName?.Trim() ?? "Planning Poker";
        if (gameName is not { Length: >= 1 and <= 80 } || gameName.Any(char.IsControl))
            return BadRequest(new { message = "Enter a game name between 1 and 80 characters." });

        var deck = PokerDecks.Find(request.Deck, request.CustomCards);
        if (deck is null)
            return BadRequest(new { message = "Choose a deck or add 2 to 24 distinct cards of up to 12 characters each." });

        return Ok(await rooms.Create(name, gameName, deck, request.AutoReveal, request.Appearance, visitors.GetOrCreate(HttpContext),
            visitors.ProtectSession, HttpContext.RequestAborted));
    }

    [HttpPost("{code}/join")]
    [EnableRateLimiting("RoomEntry")]
    public async Task<IActionResult> Join(string code, JoinRoomRequest request)
    {
        var name = ValidName(request.Name);
        if (name is null) return BadRequest(NameError);
        if (request.Appearance?.IsValid() == false) return BadRequest(AppearanceError);

        var visitor = visitors.GetOrCreate(HttpContext);
        return await rooms.Access<IActionResult>(code, room =>
        {
            if (room is null) return MissingRoom();
            if (room.FindVisitor(visitor) is { ProtectedSession: { } protectedSession } existing)
            {
                var token = visitors.RestoreSession(protectedSession);
                room.RefreshPresence(existing);
                return Ok(new JoinedRoom(room.Code, token, room.Snapshot(existing)));
            }
            if (room.Players.Count >= 32) return Conflict(new { message = "This room is full." });
            return Ok(room.Join(name, request.Appearance, visitor, visitors.ProtectSession));
        }, HttpContext.RequestAborted, visitor);
    }

    [HttpGet("{code}")]
    public Task<IActionResult> GetRoom(string code) => WithPlayer(code, (room, player) => Ok(room.Snapshot(player)));

    [HttpPut("{code}/appearance")]
    [RequestSizeLimit(2048)]
    public Task<IActionResult> SetAppearance(string code, AppearanceRequest request) => WithPlayer(code, (room, player) =>
    {
        if (!request.Appearance.IsValid()) return BadRequest(AppearanceError);
        var appearance = request.Appearance.FitToModel();
        if (player.Appearance == appearance) return Ok(room.Snapshot(player));
        player.Appearance = appearance;
        return Updated(room, player);
    });

    [HttpPut("{code}/name")]
    public Task<IActionResult> Rename(string code, NameRequest request) => WithPlayer(code, (room, player) =>
    {
        var name = ValidName(request.Name);
        if (name is null) return BadRequest(NameError);

        player.Name = name;
        return Updated(room, player);
    });

    [HttpPut("{code}/vote")]
    public Task<IActionResult> Vote(string code, VoteRequest request) => WithPlayer(code, (room, player) =>
        RoundResult(room, player, room.Vote(player, request.Round, request.Vote)));

    [HttpPut("{code}/story")]
    public Task<IActionResult> Story(string code, StoryRequest request) => WithHost(code, (room, host) =>
        RoundResult(room, host, room.SetStory(request.Round, request.Story)));

    [HttpPost("{code}/reveal")]
    public Task<IActionResult> Reveal(string code, RoundRequest request) => WithHost(code, (room, host) =>
        RoundResult(room, host, room.Reveal(request.Round)));

    [HttpPost("{code}/next")]
    public Task<IActionResult> NextRound(string code, RoundRequest request) => WithHost(code, (room, host) =>
        RoundResult(room, host, room.Advance(request.Round)));

    [HttpPut("{code}/host")]
    public Task<IActionResult> TransferHost(string code, TransferHostRequest request) => WithHost(code, (room, host) =>
        RoundResult(room, host, room.TransferHost(request.PlayerId)));

    [HttpPost("{code}/toss")]
    public Task<IActionResult> TossChip(string code) => WithPlayer(code, (room, player) =>
    {
        if (!room.TryTossChip(player))
        {
            Response.Headers.RetryAfter = "1";
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { message = "Give your chip a moment to land before tossing another." });
        }

        return Updated(room, player);
    });

    [HttpPut("{code}/backstage")]
    public Task<IActionResult> SetBackstage(string code, PositionRequest request) => WithPlayer(code, (room, player) =>
    {
        if (request.Open is not bool open) return BadRequest(new { message = "Choose a door position." });
        if (room.BackstageOpen == open) return Ok(room.Snapshot(player));
        room.BackstageOpen = open;
        return Updated(room, player);
    });

    [HttpPut("{code}/cabinet")]
    public Task<IActionResult> SetCabinet(string code, PositionRequest request) => WithPlayer(code, (room, player) =>
    {
        if (request.Open is not bool open) return BadRequest(new { message = "Choose a wall position." });
        if (room.CabinetOpen == open) return Ok(room.Snapshot(player));
        room.CabinetOpen = open;
        return Updated(room, player);
    });

    [HttpPut("{code}/lights")]
    public Task<IActionResult> SetLights(string code, LightsRequest request) => WithPlayer(code, (room, player) =>
    {
        if (request.Off is not bool off) return BadRequest(new { message = "Choose a switch position." });
        if (room.LightsOff == off) return Ok(room.Snapshot(player));
        room.LightsOff = off;
        return Updated(room, player);
    });

    [HttpPost("{code}/window-cleaner")]
    public Task<IActionResult> CallWindowCleaner(string code) => WithPlayer(code, (room, player) =>
        room.CallWindowCleaner() ? Updated(room, player) : Ok(room.Snapshot(player)));

    [HttpPost("{code}/confetti")]
    public Task<IActionResult> Celebrate(string code) => WithPlayer(code, (room, player) =>
        room.TryCelebrate() ? Updated(room, player) : Ok(room.Snapshot(player)));

    [HttpPost("{code}/tic-tac-toe")]
    [RequestSizeLimit(1024)]
    public Task<IActionResult> PlayTicTacToe(string code, TicTacToeRequest request) => WithPlayer(code, (room, player) =>
        room.PlayTicTacToe(player, request.Action, request.GameId, request.Revision, request.Cell) switch
        {
            TicTacToeOutcome.Applied => Updated(room, player),
            TicTacToeOutcome.AlreadyJoined => Ok(room.Snapshot(player)),
            TicTacToeOutcome.InvalidRequest => BadRequest(new { message = "Choose a valid tic-tac-toe action and board revision." }),
            TicTacToeOutcome.StaleBoard => Conflict(new { message = "The board has changed. Check the latest position and try again." }),
            TicTacToeOutcome.IllegalPlay => Conflict(new { message = "That play is unavailable. Check your seat and turn." }),
            _ => throw new ArgumentOutOfRangeException(nameof(request))
        });

    [HttpPost("{code}/avatar-flames")]
    public Task<IActionResult> StartAvatarFlames(string code) => WithPlayer(code, (room, player) =>
        room.TryStartAvatarFlames(player) ? Updated(room, player) : Ok(room.Snapshot(player)));

    [HttpDelete("{code}/players/me")]
    public Task<IActionResult> Leave(string code) => WithPlayer(code, (room, player) =>
    {
        room.RemovePlayer(player);
        return NoContent();
    });

    [HttpPost("{code}/players/me/disconnect")]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(4096)]
    public Task<IActionResult> Disconnect(string code, [FromForm] string token)
    {
        if (!origins.Allows(Request.Headers.Origin.ToString()))
            return Task.FromResult<IActionResult>(StatusCode(403));

        return WithPlayer(code, (room, player) =>
        {
            room.ScheduleDisconnect(player);
            return NoContent();
        }, "Bearer " + token);
    }

    private Task<IActionResult> WithPlayer(string code, Func<PokerRoom, Player, IActionResult> action,
        string? disconnectAuthorization = null) =>
        rooms.Access<IActionResult>(code, room =>
        {
            if (room is null) return MissingRoom();
            var player = room.FindPlayer(disconnectAuthorization ?? Request.Headers.Authorization.ToString());
            if (player is null)
                return Unauthorized(new { message = "Your room session has ended. Join again to continue." });

            if (disconnectAuthorization is null)
            {
                room.RefreshPresence(player);
                // Upgrade existing seats only after their bearer token proves ownership.
                if (player.VisitorId is null)
                    room.IdentifyVisitor(player, visitors.GetOrCreate(HttpContext),
                        Request.Headers.Authorization.ToString()[7..], visitors.ProtectSession);
            }
            return action(room, player);
        }, HttpContext.RequestAborted);

    private Task<IActionResult> WithHost(string code, Func<PokerRoom, Player, IActionResult> action) =>
        WithPlayer(code, (room, player) => room.HostId == player.Id
            ? action(room, player)
            : StatusCode(403, new { message = "Only the host can manage the round." }));

    private IActionResult Updated(PokerRoom room, Player player)
    {
        room.Version++;
        return Ok(room.Snapshot(player));
    }

    private IActionResult MissingRoom() => NotFound(new { message = "Room not found. Check the room code." });
    private IActionResult RoundResult(PokerRoom room, Player player, RoundOutcome outcome) => outcome switch
    {
        RoundOutcome.Applied => Updated(room, player),
        RoundOutcome.StaleRound => Conflict(new { message = "This round has changed. Try again." }),
        RoundOutcome.NoVotes => Conflict(new { message = "Wait for at least one vote before revealing." }),
        RoundOutcome.InvalidVote => BadRequest(new { message = "Choose a card from the deck." }),
        RoundOutcome.StoryTooLong => BadRequest(new { message = "Use at most 160 characters for the story." }),
        RoundOutcome.InvalidHost => BadRequest(new { message = "Choose another player at the table." }),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome))
    };

    private static string? ValidName(string? value) => value?.Trim() is { Length: >= 1 and <= 40 } name ? name : null;

    public sealed record NameRequest(string? Name);
    public sealed record JoinRoomRequest(string? Name, PokerAppearance? Appearance);
    public sealed record AppearanceRequest(PokerAppearance Appearance);
    public sealed record CreateRoomRequest(string? Name, string? GameName, string? Deck, string[]? CustomCards,
        bool AutoReveal, PokerAppearance? Appearance);
    public sealed record VoteRequest(int Round, string? Vote);
    public sealed record StoryRequest(int Round, string? Story);
    public sealed record RoundRequest(int Round);
    public sealed record TransferHostRequest(int PlayerId);
    public sealed record PositionRequest(bool? Open);
    public sealed record LightsRequest(bool? Off);
    public sealed record TicTacToeRequest(string? Action, long? GameId = null, long? Revision = null, int? Cell = null);
}
