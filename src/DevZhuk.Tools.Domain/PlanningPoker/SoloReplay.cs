namespace DevZhuk.Tools.Domain.PlanningPoker;

// Replay only the deterministic game rules. No client-supplied score, board or clock is trusted.
public static class SoloReplay
{
    public static int? Score(string? game, uint seed, string? moves)
    {
        if (seed == 0 || moves is not { Length: > 0 and <= 32768 }) return null;
        var initial = Next(ref seed);
        return game switch
        {
            "snake" => Snake(seed, moves),
            "blocks" => Blocks(seed, initial, moves),
            _ => null
        };
    }

    // Keep in sync with the browser. Consume one draw at startup and one for every
    // command, including a rejected turn or a move blocked by a wall.
    private static double Next(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return state / 4294967296d;
    }

    private static int? Snake(uint seed, string moves)
    {
        const int side = 16;
        var body = new Queue<int>([50, 51, 52, 53]);
        var occupied = new bool[side * side];
        foreach (var cell in body) occupied[cell] = true;
        var head = 53;
        var chip = 59;
        var heading = 1;
        var turns = new Queue<int>(2);
        var score = 0;
        for (var i = 0; i < moves.Length; i++)
        {
            var random = Next(ref seed);
            if (moves[i] != 't')
            {
                var turn = moves[i] switch { 'l' => -1, 'r' => 1, 'u' => -side, 'd' => side, _ => 0 };
                if (turn == 0) return null;
                if (turns.Count == 2) continue;
                var from = turns.Count == 0 ? heading : turns.Peek();
                if (Math.Abs(from) != Math.Abs(turn)) turns.Enqueue(turn);
                continue;
            }

            if (turns.TryDequeue(out var direction)) heading = direction;
            var next = head + heading;
            // The snake can step onto its own tail when the tail moves away.
            if (next != chip) occupied[body.Dequeue()] = false;
            if (next < 0 || next >= occupied.Length || Math.Abs(next % side - head % side) > 1 || occupied[next])
                return i == moves.Length - 1 ? score : null;

            head = next;
            occupied[head] = true;
            body.Enqueue(head);
            if (head != chip) continue;

            score += 10;
            var empty = occupied.Length - body.Count;
            if (empty == 0) return i == moves.Length - 1 ? score : null;
            var skip = (int)(random * empty);
            for (chip = 0; chip < occupied.Length; chip++)
                if (!occupied[chip] && skip-- == 0) break;
        }
        return score;
    }

    // Precompute rotations once so even a long sequence of rotate commands allocates no pieces.
    private sealed class Shape((int X, int Y)[] cells)
    {
        public readonly (int X, int Y)[] Cells = cells;
        public readonly int Width = cells.Max(c => c.X) + 1;
        public readonly int Height = cells.Max(c => c.Y) + 1;
    }

    private static Shape[] Rotations(params (int X, int Y)[] cells)
    {
        var result = new Shape[4];
        for (var i = 0; i < result.Length; i++)
        {
            var shape = result[i] = new Shape(cells);
            cells = cells.Select(c => (shape.Height - c.Y - 1, c.X)).ToArray();
        }
        return result;
    }

    private static readonly Shape[][] Pieces =
    [
        Rotations((0, 0), (1, 0)),
        Rotations((0, 0), (0, 1), (1, 1)),
        Rotations((0, 0), (1, 0), (2, 0)),
        Rotations((0, 0), (1, 0), (1, 1), (2, 1)),
        Rotations((0, 0), (2, 0), (0, 1), (1, 1), (2, 1)),
        Rotations((1, 0), (0, 1), (1, 1), (2, 1), (1, 2)),
        Rotations((0, 0))
    ];

    private static int? Blocks(uint seed, double initial, string moves)
    {
        const int width = 9, height = 13, fullRow = (1 << width) - 1, stud = 6;
        var rows = new int[height]; // One bit per occupied column.
        var piece = 1;
        var next = (int)(initial * stud);
        var rotation = 0;
        var active = Pieces[piece][rotation];
        var x = (width - active.Width) / 2;
        var y = 0;
        var placed = 0;
        var score = 0;

        bool Fits(Shape shape, int left, int top)
        {
            if (left < 0 || left + shape.Width > width || top + shape.Height > height) return false;
            foreach (var (dx, dy) in shape.Cells)
                if ((rows[top + dy] & (1 << (left + dx))) != 0) return false;
            return true;
        }

        for (var i = 0; i < moves.Length; i++)
        {
            var random = Next(ref seed);
            switch (moves[i])
            {
                case 'l' or 'r':
                    var left = x + (moves[i] == 'l' ? -1 : 1);
                    if (Fits(active, left, y)) x = left;
                    continue;
                case 'u':
                    var turn = (rotation + 1) % 4;
                    var rotated = Pieces[piece][turn];
                    var rx = Math.Min(x, width - rotated.Width);
                    var ry = Math.Min(y, height - rotated.Height);
                    if (Fits(rotated, rx, ry)) (active, rotation, x, y) = (rotated, turn, rx, ry);
                    continue;
                case 'd' or 't':
                    if (Fits(active, x, y + 1))
                    {
                        y++;
                        continue;
                    }
                    break;
                case 'x':
                    while (Fits(active, x, y + 1)) y++;
                    break;
                default: return null;
            }

            foreach (var (dx, dy) in active.Cells) rows[y + dy] |= 1 << (x + dx);
            var free = height;
            for (var row = height - 1; row >= 0; row--)
                if (rows[row] != fullRow) rows[--free] = rows[row];
            Array.Clear(rows, 0, free);
            score += active.Cells.Length + 100 * free * free;
            placed++;
            piece = next;
            next = (placed + 2) % 7 == 0 ? stud : (int)(random * stud);
            rotation = 0;
            active = Pieces[piece][rotation];
            x = (width - active.Width) / 2;
            y = 0;
            if (!Fits(active, x, y)) return i == moves.Length - 1 ? score : null;
        }
        return score;
    }
}
