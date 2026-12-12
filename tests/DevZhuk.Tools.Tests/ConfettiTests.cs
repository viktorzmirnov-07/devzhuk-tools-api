using DevZhuk.Tools.Domain.PlanningPoker;
using Xunit;

namespace DevZhuk.Tools.Tests;

public sealed class ConfettiTests
{
    [Fact]
    public void TheWholeRoomSeesOneBurstWithoutChangingVotes()
    {
        var room = new PokerRoom { Code = "AABB112233" };
        room.Join("Host", null, Guid.NewGuid(), t => t);
        room.Join("Guest", null, Guid.NewGuid(), t => t);
        var host = room.Players[0];
        var guest = room.Players[1];
        room.Vote(host, 1, "5");
        Assert.Null(room.Snapshot(host).Confetti);
        Assert.True(room.TryCelebrate());
        var signal = Assert.IsType<TimedEffect>(room.Snapshot(host).Confetti);
        Assert.Equal(signal.Id, room.Snapshot(guest).Confetti?.Id);
        Assert.False(room.TryCelebrate());
        Assert.Equal("5", room.Snapshot(host).YourVote);
        Assert.Null(room.Snapshot(guest).Players[0].Vote);
        room.ConfettiStartedAt = signal.Id - 5000;
        Assert.Null(room.Snapshot(guest).Confetti);
        Assert.False(room.TryCelebrate());
        room.ConfettiStartedAt = signal.Id - 9000;
        Assert.True(room.TryCelebrate());
    }
}
