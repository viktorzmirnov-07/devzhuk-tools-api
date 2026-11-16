using DevZhuk.API.PlanningPoker;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;

namespace DevZhuk.API.Controllers;

[ApiController]
[Route("api/poker/rooms")]
[EnableCors("PlanningPoker")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PokerController(PokerRooms rooms) : ControllerBase
{
    private static readonly HashSet<string> Cards = ["0", "1", "2", "3", "5", "8", "13", "21", "?", "☕"];
    private static readonly object NameError = new { message = "Enter a name between 1 and 40 characters." };

    [HttpPost]
    public IActionResult Create(NameRequest request)
    {
        var name = ValidName(request.Name);
        return name is null ? BadRequest(NameError) : Ok(rooms.Create(name));
    }

    [HttpPost("{code}/join")]
    public IActionResult Join(string code, NameRequest request)
    {
        var name = ValidName(request.Name);
        if (name is null) return BadRequest(NameError);

        return rooms.Access<IActionResult>(code, room =>
        {
            if (room is null) return MissingRoom();
            if (room.Players.Count >= 32) return Conflict(new { message = "This room is full." });
            return Ok(room.Join(name));
        });
    }

    [HttpGet("{code}")]
    public IActionResult GetRoom(string code) => WithPlayer(code, (room, player) => Ok(room.Snapshot(player)));

    [HttpPut("{code}/name")]
    public IActionResult Rename(string code, NameRequest request) => WithPlayer(code, (room, player) =>
    {
        var name = ValidName(request.Name);
        if (name is null) return BadRequest(NameError);

        player.Name = name;
        return Updated(room, player);
    });

    [HttpPut("{code}/vote")]
    public IActionResult Vote(string code, VoteRequest request) => WithPlayer(code, (room, player) =>
    {
        if (request.Round != room.Round || room.Revealed) return RoundChanged();
        if (request.Vote is not null && !Cards.Contains(request.Vote))
            return BadRequest(new { message = "Choose a card from the deck." });

        player.Vote = request.Vote;
        return Updated(room, player);
    });

    [HttpPut("{code}/story")]
    public IActionResult Story(string code, StoryRequest request) => WithHost(code, (room, host) =>
    {
        if (request.Round != room.Round || room.Revealed) return RoundChanged();
        var title = request.Story?.Trim() ?? "";
        if (title.Length > 160) return BadRequest(new { message = "Use at most 160 characters for the story." });

        room.Story = title;
        return Updated(room, host);
    });

    [HttpPost("{code}/reveal")]
    public IActionResult Reveal(string code, RoundRequest request) => WithHost(code, (room, host) =>
    {
        if (request.Round != room.Round) return RoundChanged();
        if (room.Players.All(player => player.Vote is null))
            return Conflict(new { message = "Wait for at least one vote before revealing." });

        room.Revealed = true;
        return Updated(room, host);
    });

    [HttpPost("{code}/next")]
    public IActionResult NextRound(string code, RoundRequest request) => WithHost(code, (room, host) =>
    {
        if (request.Round != room.Round || !room.Revealed) return RoundChanged();

        room.Round++;
        room.Revealed = false;
        room.Story = "";
        foreach (var player in room.Players) player.Vote = null;
        return Updated(room, host);
    });

    [HttpDelete("{code}/players/me")]
    public IActionResult Leave(string code) => WithPlayer(code, (room, player) =>
    {
        room.Players.Remove(player);
        room.Version++;
        if (room.Players.Count == 0) rooms.Remove(code);
        return NoContent();
    });

    private IActionResult WithPlayer(string code, Func<PokerRoom, Player, IActionResult> action) =>
        rooms.Access<IActionResult>(code, room =>
        {
            if (room is null) return MissingRoom();
            var authorization = Request.Headers.Authorization.ToString();
            var player = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? room.Players.Find(p => p.Token == authorization[7..])
                : null;
            return player is null
                ? Unauthorized(new { message = "Your room session has ended. Join again to continue." })
                : action(room, player);
        });

    private IActionResult WithHost(string code, Func<PokerRoom, Player, IActionResult> action) =>
        WithPlayer(code, (room, player) => room.HostId == player.Id
            ? action(room, player)
            : StatusCode(403, new { message = "Only the host can manage the round." }));

    private IActionResult Updated(PokerRoom room, Player player)
    {
        room.Version++;
        return Ok(room.Snapshot(player));
    }

    private IActionResult MissingRoom() => NotFound(new { message = "Room not found. Check the room code." });
    private IActionResult RoundChanged() => Conflict(new { message = "This round has changed. Try again." });
    private static string? ValidName(string? value) => value?.Trim() is { Length: >= 1 and <= 40 } name ? name : null;

    public sealed record NameRequest(string? Name);
    public sealed record VoteRequest(int Round, string? Vote);
    public sealed record StoryRequest(int Round, string? Story);
    public sealed record RoundRequest(int Round);
}
