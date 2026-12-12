namespace DevZhuk.Tools.Domain.PlanningPoker;

public sealed record JoinedRoom(string Code, string Token, RoomSnapshot Room);
public sealed record RoomSnapshot(
    string Code, string GameName, string[] Deck, long Version, int Round, string Story, bool Revealed, int HostId,
    int PlayerId, string? YourVote, PlayerSnapshot[] Players, long ChipTossCount, ChipToss[] ChipTosses,
    bool BackstageOpen, bool LightsOff, CleanerVisit? WindowCleaner, AvatarFlameVisit? AvatarFlames, TimedEffect? Confetti,
    TicTacToeLobby? TicTacToe, bool CabinetOpen);
public sealed record TimedEffect(long Id, int ElapsedMs);
public sealed record CleanerVisit(long Id, int ElapsedMs);
public sealed record AvatarFlameVisit(long Id, int PlayerId, int ElapsedMs);
public sealed record PlayerSnapshot(int Id, string Name, bool HasVoted, string? Vote, PokerAppearance Appearance, int LastSipRound, int? SeatIndex);
public sealed record ChipToss(long Id, int PlayerId);
