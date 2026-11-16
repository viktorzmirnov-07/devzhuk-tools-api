using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace DevZhuk.API.PlanningPoker;

internal sealed class PokerRoom
{
    private static readonly TimeSpan PresenceTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan PresenceRefresh = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DisconnectGrace = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ChipTossCooldown = TimeSpan.FromMilliseconds(700);
    private const int RecentChipTossLimit = 96;

    public PokerRoom() { }

    public required string Code { get; init; }
    public string GameName { get; init; } = "Planning Poker";
    public string[] Deck { get; init; } = PokerDecks.Fibonacci;
    public bool AutoReveal { get; init; }
    public List<Player> Players { get; init; } = [];
    public int NextPlayerId { get; set; } = 1;
    public int? AssignedHostId { get; set; }
    [JsonIgnore]
    public int HostId => AssignedHostId ?? Players[0].Id;
    public int Round { get; set; } = 1;
    public string Story { get; set; } = "";
    public bool Revealed { get; set; }
    public long Version { get; set; }
    public long ChipTossCount { get; set; }
    public List<ChipToss> ChipTosses { get; init; } = [];
    [JsonIgnore]
    public bool PresenceChanged { get; private set; }

    public JoinedRoom Join(string name, Guid? visitor = null, Func<string, string>? protectSession = null)
    {
        var token = RandomNumberGenerator.GetHexString(64);
        var player = new Player(NextPlayerId++, HashToken(token), name)
        {
            LastSeenAt = DateTimeOffset.UtcNow,
            VisitorId = visitor,
            ProtectedSession = protectSession?.Invoke(token)
        };
        Players.Add(player);
        Version++;
        return new JoinedRoom(Code, token, Snapshot(player));
    }

    public Player? FindVisitor(Guid visitor) => Players.Find(player => player.VisitorId == visitor);

    public void IdentifyVisitor(Player player, Guid visitor, string token, Func<string, string> protectSession)
    {
        if (player.VisitorId is not null || FindVisitor(visitor) is not null) return;
        player.VisitorId = visitor;
        player.ProtectedSession = protectSession(token);
        PresenceChanged = true;
    }

    public Player? FindPlayer(string authorization)
    {
        if (authorization.Length != 71 || !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return null;

        var tokenHash = HashToken(authorization[7..]);
        return Players.Find(player => player.TokenHash == tokenHash);
    }

    public void RefreshPresence(Player player)
    {
        var now = DateTimeOffset.UtcNow;
        if (player.DisconnectAfter is null && now - player.LastSeenAt < PresenceRefresh) return;

        player.LastSeenAt = now;
        player.DisconnectAfter = null;
        PresenceChanged = true;
    }

    public void ScheduleDisconnect(Player player)
    {
        player.DisconnectAfter = DateTimeOffset.UtcNow + DisconnectGrace;
        PresenceChanged = true;
    }

    public bool TryTossChip(Player player)
    {
        var now = DateTimeOffset.UtcNow;
        if (player.LastChipTossAt is { } previous && now - previous < ChipTossCooldown) return false;

        player.LastChipTossAt = now;
        ChipTosses.Add(new ChipToss(++ChipTossCount, player.Id));
        // Older chips remain represented by the total, keeping room snapshots bounded.
        if (ChipTosses.Count > RecentChipTossLimit)
            ChipTosses.RemoveRange(0, ChipTosses.Count - RecentChipTossLimit);

        return true;
    }

    public void RemoveInactivePlayers()
    {
        var now = DateTimeOffset.UtcNow;
        if (Players.RemoveAll(player => PresenceEnds(player) <= now) == 0) return;

        RestoreHost();
        Version++;
    }

    public void RemovePlayer(Player player)
    {
        Players.Remove(player);
        RestoreHost();
        Version++;
    }

    private void RestoreHost()
    {
        if (AssignedHostId is int host && Players.All(player => player.Id != host))
            AssignedHostId = null;
    }

    public DateTimeOffset NextPresenceExpiry() => Players.Min(PresenceEnds);

    private static DateTimeOffset PresenceEnds(Player player) => player.DisconnectAfter ?? player.LastSeenAt + PresenceTimeout;

    public RoomSnapshot Snapshot(Player player) => new(
        Code, GameName, Deck, Version, Round, Story, Revealed, HostId, player.Id, player.Vote,
        Players.Select(p => new PlayerSnapshot(p.Id, p.Name, p.Vote is not null, Revealed ? p.Vote : null))
            .ToArray(), ChipTossCount, ChipTosses.ToArray());

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

internal sealed class Player(int id, string tokenHash, string name)
{
    public int Id { get; } = id;
    public string TokenHash { get; } = tokenHash;
    public string Name { get; set; } = name;
    public string? Vote { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? DisconnectAfter { get; set; }
    public DateTimeOffset? LastChipTossAt { get; set; }
    public Guid? VisitorId { get; set; }
    public string? ProtectedSession { get; set; }
}

internal sealed record JoinedRoom(string Code, string Token, RoomSnapshot Room);
internal sealed record RoomSnapshot(
    string Code, string GameName, string[] Deck, long Version, int Round, string Story, bool Revealed, int HostId,
    int PlayerId, string? YourVote, PlayerSnapshot[] Players, long ChipTossCount, ChipToss[] ChipTosses);
internal sealed record PlayerSnapshot(int Id, string Name, bool HasVoted, string? Vote);
internal sealed record ChipToss(long Id, int PlayerId);
