using System.Text.Json;
using DevZhuk.Tools.Domain.PlanningPoker;
using Xunit;
using static DevZhuk.Tools.Domain.PlanningPoker.TicTacToeOutcome;

namespace DevZhuk.Tools.Tests;

public sealed class TicTacToeTests
{
    private static PokerRoom Table(int count = 3)
    {
        var room = new PokerRoom { Code = "AABB112233" };
        for (var i = 0; i < count; i++)
            room.Join($"Player {i}", null, Guid.NewGuid(), t => t);
        return room;
    }

    private static TicTacToeGame Seat(PokerRoom room, int index)
    {
        var id = room.Players[index].Id;
        return Assert.Single(room.TicTacToe!.Games, game => game.XId == id || game.OId == id);
    }

    private static TicTacToeGame Join(PokerRoom room, int index)
    {
        Assert.Equal(Applied, room.PlayTicTacToe(room.Players[index], "join"));
        return Seat(room, index);
    }

    private static TicTacToeGame Apply(PokerRoom room, int index, string action, int? cell = null)
    {
        var game = Seat(room, index);
        Assert.Equal(Applied, room.PlayTicTacToe(room.Players[index], action, game.Id, game.Revision, cell));
        var current = Seat(room, index);
        Assert.Equal(game.Id, current.Id);
        Assert.Equal(game.Revision + 1, current.Revision);
        return current;
    }

    private static PokerRoom Game(params int[] moves)
    {
        var room = Table();
        Join(room, 0);
        Join(room, 1);
        for (var i = 0; i < moves.Length; i++)
            Apply(room, i % 2, "move", moves[i]);
        return room;
    }

    [Fact]
    public void RepeatedJoinsAreIdempotentAndSpectatorsCanOnlyWatch()
    {
        var room = Table();
        var (a, b, c) = (room.Players[0], room.Players[1], room.Players[2]);
        Assert.Null(room.Snapshot(a).TicTacToe);
        var waiting = Join(room, 0);
        Assert.Equal(a.Id, waiting.XId);
        Assert.Null(waiting.OId);
        Assert.Null(waiting.Turn);
        Assert.Equal(AlreadyJoined, room.PlayTicTacToe(a, "join"));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(a, "move", waiting.Id, waiting.Revision, 0));
        var ready = Join(room, 1);
        Assert.Equal(b.Id, ready.OId);
        Assert.Equal("X", ready.Turn);
        Assert.Equal(AlreadyJoined, room.PlayTicTacToe(a, "join"));
        Assert.Equal(2, room.TicTacToe!.Revision);
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(c, "leave", ready.Id, ready.Revision));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(c, "move", ready.Id, ready.Revision, 0));
        Assert.Same(ready, Assert.Single(room.Snapshot(c).TicTacToe!.Games));
    }

    [Fact]
    public void FullTablePairsByJoinOrderAndNeverSharesRevisionsAcrossGames()
    {
        var room = Table(32);
        var order = Enumerable.Range(0, 32).Reverse().ToArray();
        foreach (var seat in order) Join(room, seat);
        var games = room.TicTacToe!.Games;
        Assert.Equal(16, games.Length);
        Assert.Equal(16, games.Select(g => g.Id).Distinct().Count());
        for (var i = 0; i < games.Length; i++)
        {
            Assert.Equal(room.Players[order[i * 2]].Id, games[i].XId);
            Assert.Equal(room.Players[order[i * 2 + 1]].Id, games[i].OId);
        }
        Apply(room, 31, "move", 0);
        var other = games[1];
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(room.Players[31], "move", other.Id, other.Revision, 1));
        Assert.Equal(Applied, room.PlayTicTacToe(room.Players[29], "move", other.Id, other.Revision, 1));
        Assert.Equal("X........", Seat(room, 31).Board);
        Assert.Equal(".X.......", Seat(room, 29).Board);
        Assert.Same(games[2], Seat(room, 27));
    }

    [Fact]
    public void InvalidCommandsAndRacingMovesCannotAlterTheBoard()
    {
        var room = Game();
        var a = room.Players[0];
        var b = room.Players[1];
        var ready = Seat(room, 0);
        var (id, rev) = (ready.Id, ready.Revision);
        Assert.Equal(InvalidRequest, room.PlayTicTacToe(a, "move", id, rev));
        Assert.Equal(InvalidRequest, room.PlayTicTacToe(a, "move", id, null, 0));
        Assert.Equal(InvalidRequest, room.PlayTicTacToe(a, "move", null, rev, 0));
        Assert.Equal(InvalidRequest, room.PlayTicTacToe(a, "move", id, rev, -1));
        Assert.Equal(InvalidRequest, room.PlayTicTacToe(a, "move", id, rev, 9));
        Assert.Equal(InvalidRequest, room.PlayTicTacToe(a, "reset", id, rev));
        Assert.Equal(InvalidRequest, room.PlayTicTacToe(a, "leave", id, rev, 0));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(b, "move", id, rev, 1));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(a, "rematch", id, rev));
        var moved = Apply(room, 0, "move", 4);
        Assert.Equal("O", moved.Turn);
        Assert.Equal("....X....", moved.Board);
        Assert.Equal(StaleBoard, room.PlayTicTacToe(a, "move", id, rev, 4));
        Assert.Equal(StaleBoard, room.PlayTicTacToe(b, "move", id, rev, 1));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(b, "move", id, moved.Revision, 4));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(a, "move", id, moved.Revision, 0));
        Assert.Same(moved, Seat(room, 1));
    }

    [Theory]
    [InlineData("X", 0, 3, 1, 4, 2)]
    [InlineData("O", 0, 3, 1, 4, 8, 5)]
    [InlineData("X", 6, 3, 7, 4, 8)]
    [InlineData("X", 0, 2, 3, 5, 6)]
    [InlineData("X", 1, 2, 4, 5, 7)]
    [InlineData("X", 2, 0, 5, 3, 8)]
    [InlineData("X", 0, 1, 4, 3, 8)]
    [InlineData("X", 2, 0, 4, 3, 6)]
    [InlineData("X", 0, 1, 2, 3, 4, 5, 7, 6, 8)]
    [InlineData("draw", 0, 1, 2, 4, 3, 5, 7, 6, 8)]
    public void AllLinesAndLastCellOutcomesEndPlay(string expected, params int[] moves)
    {
        var room = Game(moves);
        var board = Seat(room, 0);
        Assert.Equal(expected, board.Result);
        Assert.Null(board.Turn);
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(room.Players[moves.Length % 2], "move", board.Id, board.Revision, 7));
    }

    [Fact]
    public void RematchSurvivesPersistenceAndSwapsSeatsAfterBothAgree()
    {
        var room = Game(0, 3, 1, 4, 2);
        Apply(room, 1, "rematch");
        room = JsonSerializer.Deserialize<PokerRoom>(JsonSerializer.Serialize(room))!;
        var board = Assert.Single(room.Snapshot(room.Players[2]).TicTacToe!.Games);
        Assert.Equal("XXXOO....", board.Board);
        Assert.Equal("X", board.Result);
        Assert.Null(board.Turn);
        Assert.Equal(room.Players[1].Id, Assert.Single(board.RematchIds));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(room.Players[1], "rematch", board.Id, board.Revision));
        Assert.Equal(IllegalPlay, room.PlayTicTacToe(room.Players[2], "rematch", board.Id, board.Revision));
        var next = Apply(room, 0, "rematch");
        Assert.Equal(board.OId, next.XId);
        Assert.Equal(board.XId, next.OId);
        Assert.Equal(".........", next.Board);
        Assert.Null(next.Result);
        Assert.Empty(next.RematchIds);
        Apply(room, 1, "move", 1);
    }

    [Fact]
    public void PokerVotesAndRoundsAreIndependentOfTheBoard()
    {
        var room = Game();
        var host = room.Players[0];
        room.Vote(host, 1, "5");
        var board = Apply(room, 0, "move", 4);
        Assert.Equal("5", room.Snapshot(host).YourVote);
        Assert.Null(room.Snapshot(room.Players[1]).Players[0].Vote);
        room.Reveal(1);
        room.Advance(1);
        Assert.Equal(2, room.Round);
        Assert.Same(board, Seat(room, 0));
        Apply(room, 1, "move", 3);
    }

    [Fact]
    public void LeavingAFullGamePairsTheOldestWaitingPlayerWithTheRemainingOpponent()
    {
        var room = Table(5);
        for (var i = 0; i < 5; i++) Join(room, i);
        var played = Apply(room, 0, "move", 3);
        var untouched = Apply(room, 2, "move", 1);
        var waiting = Seat(room, 4);
        Assert.Equal(Applied, room.PlayTicTacToe(room.Players[0], "leave", played.Id, played.Revision));
        var replacement = Seat(room, 1);
        Assert.Equal(waiting.Id, replacement.Id);
        Assert.Equal(room.Players[4].Id, replacement.XId);
        Assert.Equal(room.Players[1].Id, replacement.OId);
        Assert.Equal(".........", replacement.Board);
        Assert.Equal("X", replacement.Turn);
        Assert.Same(untouched, Seat(room, 2));
        Assert.Equal(5, room.Players.Count);
        Assert.Equal(StaleBoard, room.PlayTicTacToe(room.Players[1], "move", played.Id, played.Revision, 4));
    }

    [Fact]
    public void DisconnectGracePreservesTheGameThenVacatesDepartedSeats()
    {
        var room = Game(1);
        var board = Seat(room, 0);
        room.RemovePlayer(room.Players[2]);
        Assert.Same(board, Seat(room, 0));
        var x = room.Players[0];
        room.ScheduleDisconnect(x);
        room.RemoveInactivePlayers();
        Assert.Same(board, Seat(room, 0));
        x.DisconnectAfter = DateTimeOffset.UtcNow.AddSeconds(-1);
        var version = room.Version;
        room.RemoveInactivePlayers();
        Assert.True(room.Version > version);
        var waiting = Seat(room, 0);
        Assert.Equal(board.OId, waiting.XId);
        Assert.Null(waiting.OId);
        Assert.Equal(".........", waiting.Board);
        Assert.Equal(Applied, room.PlayTicTacToe(room.Players[0], "leave", waiting.Id, waiting.Revision));
        Assert.Empty(room.TicTacToe!.Games);
        var fresh = Join(room, 0);
        Assert.NotEqual(waiting.Id, fresh.Id);
        Assert.NotEqual(board.Id, fresh.Id);
    }

    [Fact]
    public void SimultaneousDeparturesOnlyRequeueRemainingPlayers()
    {
        var room = Table(7);
        for (var i = 0; i < 7; i++) Join(room, i);
        var untouched = Apply(room, 4, "move", 5);
        var expired = DateTimeOffset.UtcNow.AddMinutes(-4);
        foreach (var i in new[] { 0, 3, 6 }) room.Players[i].LastSeenAt = expired;
        room.RemoveInactivePlayers();
        Assert.Equal(2, room.TicTacToe!.Games.Length);
        Assert.Same(untouched, Seat(room, 2));
        var replacement = Seat(room, 0);
        Assert.Equal(room.Players[0].Id, replacement.XId);
        Assert.Equal(room.Players[1].Id, replacement.OId);
    }
}
