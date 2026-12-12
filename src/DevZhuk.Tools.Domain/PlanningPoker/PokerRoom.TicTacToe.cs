namespace DevZhuk.Tools.Domain.PlanningPoker;

public enum TicTacToeOutcome { Applied, AlreadyJoined, InvalidRequest, StaleBoard, IllegalPlay }

public sealed partial class PokerRoom
{
    public TicTacToeLobby? TicTacToe { get; set; }

    public TicTacToeOutcome PlayTicTacToe(Player player, string? action,
        long? gameId = null, long? revision = null, int? cell = null)
    {
        if (!Players.Contains(player)) return TicTacToeOutcome.IllegalPlay;

        var lobby = TicTacToe ?? new TicTacToeLobby(0, []);
        // Room storage serializes joins. A client never needs to know which seat was vacant.
        if (action == "join")
        {
            if (cell.HasValue) return TicTacToeOutcome.InvalidRequest;
            if (lobby.Games.Any(game => game.Contains(player.Id))) return TicTacToeOutcome.AlreadyJoined;
            TicTacToe = lobby.Enqueue(player.Id);
            return TicTacToeOutcome.Applied;
        }

        if (gameId is null or <= 0 || revision is null or < 0 || action is not ("leave" or "move" or "rematch") ||
            (action == "move" ? cell is not (>= 0 and < 9) : cell is not null))
            return TicTacToeOutcome.InvalidRequest;

        var game = lobby.Games.FirstOrDefault(g => g.Id == gameId);
        if (game is null || revision != game.Revision) return TicTacToeOutcome.StaleBoard;
        if (!game.Contains(player.Id)) return TicTacToeOutcome.IllegalPlay;

        if (action == "leave")
        {
            TicTacToe = lobby.RetainPlayers(id => id != player.Id);
            return TicTacToeOutcome.Applied;
        }

        var next = game.Play(player.Id, action, cell);
        if (next is null) return TicTacToeOutcome.IllegalPlay;
        TicTacToe = lobby.Replace(next);
        return TicTacToeOutcome.Applied;
    }
}

public sealed record TicTacToeLobby(long Revision, TicTacToeGame[] Games)
{
    internal TicTacToeLobby Replace(TicTacToeGame changed) =>
        new(Revision + 1, Games.Select(game => game.Id == changed.Id ? changed : game).ToArray());

    internal TicTacToeLobby Enqueue(int id)
    {
        // The lobby revision is monotonic even with no games. A retired game ID is never reused.
        var waiting = Games.FirstOrDefault(game => game.OId is null);
        return waiting is null
            ? new(Revision + 1, [.. Games, new(Revision + 1, 1, id)])
            : Replace(new(waiting.Id, waiting.Revision + 1, waiting.XId, id));
    }

    internal TicTacToeLobby RetainPlayers(Func<int, bool> present)
    {
        // Remove all departed players before pairing survivors, including simultaneous disconnects.
        List<TicTacToeGame> kept = [];
        List<int> requeue = [];
        foreach (var game in Games)
        {
            var xPresent = present(game.XId);
            var oPresent = game.OId is int o && present(o);
            if (xPresent && (game.OId is null || oPresent)) kept.Add(game);
            else if (xPresent) requeue.Add(game.XId);
            else if (oPresent) requeue.Add(game.OId!.Value);
        }
        if (kept.Count == Games.Length) return this;
        if (requeue.Count == 0) return new(Revision + 1, [.. kept]);
        var lobby = this with { Games = [.. kept] };
        foreach (var id in requeue) lobby = lobby.Enqueue(id);
        return lobby;
    }
}

public sealed record TicTacToeGame(long Id, long Revision, int XId, int? OId = null)
{
    private static readonly (int A, int B, int C)[] Lines =
    [
        (0, 1, 2), (3, 4, 5), (6, 7, 8),
        (0, 3, 6), (1, 4, 7), (2, 5, 8),
        (0, 4, 8), (2, 4, 6)
    ];

    public string Board { get; init; } = ".........";
    public string? Turn { get; init; } = OId.HasValue ? "X" : null;
    public string? Result { get; init; }
    public int[] RematchIds { get; init; } = [];

    internal bool Contains(int id) => id == XId || id == OId;

    internal TicTacToeGame? Play(int id, string action, int? cell)
    {
        var mark = XId == id ? "X" : "O";
        return action switch
        {
            "move" when cell is int i && Turn == mark && Board[i] == '.' => Move(i, mark),
            "rematch" when Result is not null && OId is int o && !RematchIds.Contains(id) => RematchIds.Length == 0
                ? this with { Revision = Revision + 1, RematchIds = [id] }
                : new(Id, Revision + 1, o, XId),
            _ => null
        };
    }

    private TicTacToeGame Move(int index, string mark)
    {
        var board = Board.ToCharArray();
        board[index] = mark[0];
        var won = Lines.Any(line => board[line.A] == mark[0] &&
            board[line.B] == mark[0] && board[line.C] == mark[0]);
        var result = won ? mark : board.Contains('.') ? null : "draw";
        return this with
        {
            Revision = Revision + 1,
            Board = new string(board),
            Result = result,
            Turn = result is not null ? null : mark == "X" ? "O" : "X"
        };
    }
}
