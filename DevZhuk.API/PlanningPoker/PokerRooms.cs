using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;

namespace DevZhuk.API.PlanningPoker;

public sealed class PokerRooms(IMemoryCache cache)
{
    private readonly object gate = new();

    internal JoinedRoom Create(string name)
    {
        lock (gate)
        {
            string code;
            do
            {
                code = RandomNumberGenerator.GetHexString(10);
            } while (cache.TryGetValue(Key(code), out _));

            var room = new PokerRoom(code);
            cache.Set(Key(code), room, new MemoryCacheEntryOptions
            {
                SlidingExpiration = TimeSpan.FromHours(8)
            });
            return room.Join(name);
        }
    }

    internal T Access<T>(string code, Func<PokerRoom?, T> operation)
    {
        // Keep mutations and their snapshots atomic across concurrent requests.
        lock (gate)
        {
            return operation(cache.Get<PokerRoom>(Key(code)));
        }
    }

    internal void Remove(string code) => cache.Remove(Key(code));

    private static string Key(string code) => "poker:" + code.ToUpperInvariant();
}

internal sealed class PokerRoom(string code)
{
    private int nextPlayerId = 1;

    public List<Player> Players { get; } = [];
    public int HostId => Players[0].Id;
    public int Round { get; set; } = 1;
    public string Story { get; set; } = "";
    public bool Revealed { get; set; }
    public long Version { get; set; }

    public JoinedRoom Join(string name)
    {
        var player = new Player(nextPlayerId++, RandomNumberGenerator.GetHexString(64), name);
        Players.Add(player);
        Version++;
        return new JoinedRoom(code, player.Token, Snapshot(player));
    }

    public RoomSnapshot Snapshot(Player player) => new(
        code, Version, Round, Story, Revealed, HostId, player.Id, player.Vote,
        Players.Select(p => new PlayerSnapshot(p.Id, p.Name, p.Vote is not null, Revealed ? p.Vote : null))
            .ToArray());
}

internal sealed class Player(int id, string token, string name)
{
    public int Id { get; } = id;
    public string Token { get; } = token;
    public string Name { get; set; } = name;
    public string? Vote { get; set; }
}

internal sealed record JoinedRoom(string Code, string Token, RoomSnapshot Room);
internal sealed record RoomSnapshot(
    string Code, long Version, int Round, string Story, bool Revealed, int HostId,
    int PlayerId, string? YourVote, PlayerSnapshot[] Players);
internal sealed record PlayerSnapshot(int Id, string Name, bool HasVoted, string? Vote);
