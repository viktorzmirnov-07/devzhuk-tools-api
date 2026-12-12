namespace DevZhuk.Tools.Domain.PlanningPoker;

public sealed partial class PokerRoom
{
    private const int AvatarFlameDurationMilliseconds = 12_000;
    private const int AvatarFlameCooldownMilliseconds = AvatarFlameDurationMilliseconds + 2_000;

    public AvatarFlameSignal? LastAvatarFlames { get; set; }

    public bool TryStartAvatarFlames(Player player)
    {
        var startedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (LastAvatarFlames is { } last && startedAt - last.StartedAt < AvatarFlameCooldownMilliseconds) return false;

        LastAvatarFlames = new(startedAt, player.Id);
        return true;
    }

    private AvatarFlameVisit? ActiveAvatarFlames()
    {
        if (LastAvatarFlames is not { } signal) return null;
        var elapsed = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - signal.StartedAt);
        return elapsed < AvatarFlameDurationMilliseconds && Players.Any(player => player.Id == signal.PlayerId)
            ? new AvatarFlameVisit(signal.StartedAt, signal.PlayerId, (int)elapsed)
            : null;
    }
}

public sealed record AvatarFlameSignal(long StartedAt, int PlayerId);
