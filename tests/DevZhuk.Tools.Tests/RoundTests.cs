using DevZhuk.Tools.Domain.PlanningPoker;
using Xunit;

namespace DevZhuk.Tools.Tests;

public sealed class RoundTests
{
    [Fact]
    public void ASecondVoteRevealsTheRoundAndStaleCommandsLeaveTheNextRoundIntact()
    {
        var room = new PokerRoom { Code = "AAA0000999", AutoReveal = true };
        room.Join("Host", null, Guid.NewGuid(), token => token);
        room.Join("Guest", null, Guid.NewGuid(), token => token);
        var host = room.Players[0];
        var guest = room.Players[1];

        Assert.Equal(RoundOutcome.Applied, room.SetStory(1, "  Estimate  "));
        Assert.Equal(RoundOutcome.NoVotes, room.Reveal(1));
        Assert.Equal(RoundOutcome.InvalidVote, room.Vote(guest, 1, "99"));
        Assert.Equal(RoundOutcome.Applied, room.Vote(host, 1, "3"));
        Assert.Null(room.Snapshot(guest).Players[0].Vote);
        Assert.Equal("Estimate", room.Story);
        Assert.Equal(RoundOutcome.Applied, room.Vote(guest, 1, "5"));
        Assert.Equal("3", room.Snapshot(guest).Players[0].Vote);
        Assert.Equal(RoundOutcome.Applied, room.Advance(1));
        Assert.Equal(RoundOutcome.StaleRound, room.Vote(guest, 1, "8"));
        Assert.Equal(RoundOutcome.StaleRound, room.SetStory(1, "stale"));
        Assert.Equal(2, room.Round);
        Assert.False(room.Revealed);
        Assert.All(room.Players, p => Assert.Null(p.Vote));
        Assert.Empty(room.Story);
    }
}
