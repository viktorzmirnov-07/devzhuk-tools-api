namespace DevZhuk.Tools.Domain.PlanningPoker;

public sealed class Player(int id, string tokenHash, string name)
{
    public int Id { get; } = id;
    public string TokenHash { get; } = tokenHash;
    public string Name { get; set; } = name;
    public PokerAppearance Appearance { get; set; } = PokerAppearance.Default;
    public int? SeatIndex { get; set; }
    public string? Vote { get; set; }
    public int LastSipRound { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? DisconnectAfter { get; set; }
    public DateTimeOffset? LastChipTossAt { get; set; }
    public Guid? VisitorId { get; set; }
    public string? ProtectedSession { get; set; }

    public void SetVote(string? value, int round)
    {
        // Remember even a withdrawn vote between polls. Existing votes in older
        // room documents also get their round recorded when cleared.
        if (value is not null || Vote is not null) LastSipRound = round;
        Vote = value;
    }
}
