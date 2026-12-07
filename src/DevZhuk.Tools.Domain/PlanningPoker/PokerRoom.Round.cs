namespace DevZhuk.Tools.Domain.PlanningPoker;

public enum RoundOutcome { Applied, StaleRound, InvalidVote, NoVotes, StoryTooLong, InvalidHost }

public sealed partial class PokerRoom
{
    public RoundOutcome Vote(Player player, int round, string? value)
    {
        if (round != Round || Revealed) return RoundOutcome.StaleRound;
        if (value is not null && !Deck.Contains(value, StringComparer.Ordinal)) return RoundOutcome.InvalidVote;

        player.SetVote(value, Round);
        if (AutoReveal && Players.All(seat => seat.Vote is not null)) Revealed = true;
        return RoundOutcome.Applied;
    }

    public RoundOutcome SetStory(int round, string? story)
    {
        if (round != Round || Revealed) return RoundOutcome.StaleRound;
        var title = story?.Trim() ?? "";
        if (title.Length > 160) return RoundOutcome.StoryTooLong;
        Story = title;
        return RoundOutcome.Applied;
    }

    public RoundOutcome Reveal(int round)
    {
        if (round != Round) return RoundOutcome.StaleRound;
        if (Players.All(player => player.Vote is null)) return RoundOutcome.NoVotes;
        Revealed = true;
        return RoundOutcome.Applied;
    }

    public RoundOutcome Advance(int round)
    {
        if (round != Round || !Revealed) return RoundOutcome.StaleRound;
        Round++;
        Revealed = false;
        Story = "";
        foreach (var player in Players) player.SetVote(null, round);
        return RoundOutcome.Applied;
    }

    public RoundOutcome TransferHost(int playerId)
    {
        if (playerId == HostId || Players.All(player => player.Id != playerId)) return RoundOutcome.InvalidHost;
        AssignedHostId = playerId;
        return RoundOutcome.Applied;
    }
}
