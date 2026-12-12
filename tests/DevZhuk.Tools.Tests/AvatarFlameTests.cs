using System.Text.Json;
using DevZhuk.Tools.Domain.PlanningPoker;
using Xunit;

namespace DevZhuk.Tools.Tests;

public sealed class AvatarFlameTests
{
    [Fact]
    public void APlayerCanTriggerFlamesOnTheirOwnSeatWhenAlone()
    {
        var room = new PokerRoom { Code = "AAA0000999" };
        room.Join("Host", null, Guid.NewGuid(), token => token);
        var host = room.Players[0];
        Assert.True(room.TryStartAvatarFlames(host));
        Assert.Equal(host.Id, room.Snapshot(host).AvatarFlames?.PlayerId);
    }

    [Fact]
    public void AllSeatsSeeTheTriggeringPlayerAsTheTarget()
    {
        var room = new PokerRoom { Code = "AAA0000999" };
        room.Join("Host", null, Guid.NewGuid(), token => token);
        room.Join("Guest", null, Guid.NewGuid(), token => token);
        var host = room.Players[0];
        var guest = room.Players[1];
        Assert.True(room.TryStartAvatarFlames(guest));

        var effect = Assert.IsType<AvatarFlameVisit>(room.Snapshot(host).AvatarFlames);
        Assert.Equal(guest.Id, effect.PlayerId);
        var guestEffect = Assert.IsType<AvatarFlameVisit>(room.Snapshot(guest).AvatarFlames);
        Assert.Equal(effect.Id, guestEffect.Id);
        Assert.Equal(guest.Id, guestEffect.PlayerId);
        Assert.False(room.TryStartAvatarFlames(host));
        Assert.Equal(effect.Id, room.Snapshot(host).AvatarFlames?.Id);
        Assert.Equal(RoundOutcome.Applied, room.Vote(host, room.Round, "3"));

        room.RemovePlayer(guest);
        Assert.Null(room.Snapshot(host).AvatarFlames);
    }

    [Fact]
    public void ReturningSeatsSeeTheSameFireUntilItBurnsOutAndTheRoomHasTimeToCoolDown()
    {
        var room = new PokerRoom { Code = "AAA0000999" };
        room.Join("Host", null, Guid.NewGuid(), token => token);
        room.Join("Guest", null, Guid.NewGuid(), token => token);
        var now = DateTimeOffset.UtcNow;
        var started = now.AddSeconds(-10).ToUnixTimeMilliseconds();
        room.LastAvatarFlames = new(started, room.Players[1].Id);
        var restored = JsonSerializer.Deserialize<PokerRoom>(JsonSerializer.Serialize(room))!;
        var host = restored.Players[0];
        var effect = Assert.IsType<AvatarFlameVisit>(restored.Snapshot(host).AvatarFlames);
        Assert.Equal(started, effect.Id);
        Assert.True(effect.ElapsedMs >= 10_000);
        Assert.False(restored.TryStartAvatarFlames(host));

        restored.LastAvatarFlames = new(now.AddSeconds(-12).ToUnixTimeMilliseconds(), host.Id);
        Assert.Null(restored.Snapshot(host).AvatarFlames);
        Assert.False(restored.TryStartAvatarFlames(host));
        restored.LastAvatarFlames = new(now.AddSeconds(-14).ToUnixTimeMilliseconds(), host.Id);
        Assert.True(restored.TryStartAvatarFlames(host));
    }

    [Fact]
    public void PersistedRoomsDefaultToNoEffectAndExpiredEffectsDoNotReplay()
    {
        var room = JsonSerializer.Deserialize<PokerRoom>("""{"Code":"AAA0000999"}""")!;
        room.Join("Host", null, Guid.NewGuid(), token => token);
        room.Join("Guest", null, Guid.NewGuid(), token => token);
        var host = room.Players[0];
        var guest = room.Players[1];
        Assert.Null(room.Snapshot(host).AvatarFlames);

        room.LastAvatarFlames = new(DateTimeOffset.UtcNow.AddSeconds(-30).ToUnixTimeMilliseconds(), guest.Id);
        var restored = JsonSerializer.Deserialize<PokerRoom>(JsonSerializer.Serialize(room))!;
        Assert.Null(restored.Snapshot(restored.Players[0]).AvatarFlames);
        Assert.True(restored.TryStartAvatarFlames(restored.Players[1]));
        Assert.Equal(guest.Id, restored.Snapshot(restored.Players[0]).AvatarFlames?.PlayerId);
    }
}
