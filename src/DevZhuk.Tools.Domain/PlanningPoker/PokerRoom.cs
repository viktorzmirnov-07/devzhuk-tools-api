using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace DevZhuk.Tools.Domain.PlanningPoker;

public sealed partial class PokerRoom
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
    public bool BackstageOpen { get; set; }
    public bool CabinetOpen { get; set; }
    public bool LightsOff { get; set; }
    public long? WindowCleanerStartedAt { get; set; }
    public long? ConfettiStartedAt { get; set; }
    public long Version { get; set; }
    public long ChipTossCount { get; set; }
    public List<ChipToss> ChipTosses { get; init; } = [];
    [JsonIgnore]
    public bool PresenceChanged { get; private set; }

    public JoinedRoom Join(string name, PokerAppearance? appearance, Guid visitor, Func<string, string> protectSession)
    {
        var token = RandomNumberGenerator.GetHexString(64);
        var player = new Player(NextPlayerId++, HashToken(token), name)
        {
            SeatIndex = NextVacantSeat(),
            Appearance = appearance?.FitToModel() ?? PokerAppearance.Default,
            LastSeenAt = DateTimeOffset.UtcNow,
            VisitorId = visitor,
            ProtectedSession = protectSession(token)
        };
        Players.Add(player);
        Version++;
        return new JoinedRoom(Code, token, Snapshot(player));
    }

    private int NextVacantSeat() => Enumerable.Range(0, 32).First(slot => Players.All(player => player.SeatIndex != slot));

    public void RestoreLegacyPlayers()
    {
        foreach (var player in Players)
        {
            if (player.SeatIndex is null)
            {
                player.SeatIndex = NextVacantSeat();
                Version++;
            }
            var appearance = player.Appearance?.FitToModel() ?? PokerAppearance.Default;
            if (player.Appearance != appearance)
            {
                player.Appearance = appearance;
                Version++;
            }
        }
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

        PlayersRemoved();
    }

    public void RemovePlayer(Player player)
    {
        if (Players.Remove(player)) PlayersRemoved();
    }

    private void PlayersRemoved()
    {
        if (AssignedHostId is int host && Players.All(player => player.Id != host))
            AssignedHostId = null;
        TicTacToe = TicTacToe?.RetainPlayers(id => Players.Exists(player => player.Id == id));
        Version++;
    }

    public DateTimeOffset NextPresenceExpiry() => Players.Min(PresenceEnds);

    private static DateTimeOffset PresenceEnds(Player player) => player.DisconnectAfter ?? player.LastSeenAt + PresenceTimeout;

    private const int CleanerVisitMilliseconds = 7200;

    public bool TryCelebrate()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (ConfettiStartedAt is long previous && now - previous < 8000) return false;
        ConfettiStartedAt = now;
        return true;
    }

    private TimedEffect? ActiveConfetti()
    {
        if (ConfettiStartedAt is not long started) return null;
        var elapsed = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - started);
        return elapsed < 4000 ? new TimedEffect(started, (int)elapsed) : null;
    }

    public bool CallWindowCleaner()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (WindowCleanerStartedAt is long started && now - started < CleanerVisitMilliseconds) return false;
        WindowCleanerStartedAt = now;
        return true;
    }

    private CleanerVisit? ActiveCleaner()
    {
        if (WindowCleanerStartedAt is not long started) return null;
        var elapsed = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - started);
        return elapsed < CleanerVisitMilliseconds ? new CleanerVisit(started, (int)elapsed) : null;
    }

    public RoomSnapshot Snapshot(Player player) => new(
        Code, GameName, Deck, Version, Round, Story, Revealed, HostId, player.Id, player.Vote,
        Players.Select(p => new PlayerSnapshot(p.Id, p.Name, p.Vote is not null, Revealed ? p.Vote : null,
            p.Appearance, p.Vote is null ? p.LastSipRound : Round, p.SeatIndex))
            .ToArray(), ChipTossCount, ChipTosses.ToArray(), BackstageOpen, LightsOff, ActiveCleaner(), ActiveAvatarFlames(),
            ActiveConfetti(), TicTacToe, CabinetOpen);

    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
