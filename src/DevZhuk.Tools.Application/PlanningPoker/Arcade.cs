using System.Security.Cryptography;
using System.Text;
using DevZhuk.Tools.Domain.PlanningPoker;

namespace DevZhuk.Tools.Application.PlanningPoker;

public sealed record ArcadeProfile(string Key, string? Alias, bool HasCode, int Snake, int Blocks,
    int Wins, int Draws, int Losses);
public sealed record ArcadeRecord(int? Rank, string? Alias, int Score, int Wins, int Draws, int Losses, bool IsMe);
public sealed record ArcadeBoard(ArcadeProfile Profile, ArcadeRecord Mine, List<ArcadeRecord> Leaders);
public sealed record ArcadeDuel(Guid X, Guid O, string Result);

public enum ArcadeChange { Saved, ProfileChanged, AliasTaken, InvalidCode, NeedsBackup }

public interface IArcadeStore
{
    Task<ArcadeBoard> Read(Guid visitor, string game, CancellationToken ct);
    Task<ArcadeChange> SaveBest(Guid visitor, string key, string game, int score, CancellationToken ct);
    Task<ArcadeChange> Publish(Guid visitor, string key, string? alias, CancellationToken ct);
    Task<ArcadeChange> SetCode(Guid visitor, string key, string hash, CancellationToken ct);
    Task<ArcadeChange> Restore(Guid visitor, string key, string hash, CancellationToken ct);
}

public static class Arcade
{
    public static bool ValidGame(string? game) => game is "snake" or "blocks" or "tic-tac-toe";

    public static bool ValidAlias(string alias) =>
        alias.Length is >= 2 and <= 24 && alias.Any(char.IsLetterOrDigit) &&
        alias.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.');

    // Keep recovery codes independent of the poker login and room tokens.
    public static string GenerateCode()
    {
        var value = RandomNumberGenerator.GetHexString(32);
        return string.Join("-", value.Chunk(8).Select(group => new string(group)));
    }

    public static string? CodeHash(string? value)
    {
        if (value is null or { Length: > 64 }) return null;
        var hex = value.Trim().Replace("-", "").Replace(" ", "");
        return hex.Length == 32 && hex.All(char.IsAsciiHexDigit)
            ? Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(hex.ToUpperInvariant()))) : null;
    }

    // Only a move that just finished a game counts. Polls, rematch requests and
    // seats vacated mid-game must never turn into additional results.
    internal static ArcadeDuel? Completed(TicTacToeLobby? before, PokerRoom room)
    {
        if (before is null || room.TicTacToe is not { } after || ReferenceEquals(before, after)) return null;
        foreach (var game in after.Games)
        {
            if (game.Result is null || game.OId is null ||
                !before.Games.Any(g => g.Id == game.Id && g.Result is null)) continue;
            var x = room.Players.Find(p => p.Id == game.XId)?.VisitorId;
            var o = room.Players.Find(p => p.Id == game.OId)?.VisitorId;
            if (x.HasValue && o.HasValue && x != o) return new(x.Value, o.Value, game.Result);
        }
        return null;
    }
}
