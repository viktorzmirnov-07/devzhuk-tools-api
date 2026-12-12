using System.Data.Common;
using System.Text.Json;
using DevZhuk.Tools.Application.PlanningPoker;
using DevZhuk.Tools.Domain.PlanningPoker;

namespace DevZhuk.Tools.Infrastructure.PlanningPoker;

public sealed class PokerRoomStore(PokerDatabase database) : IPokerRoomStore
{
    public async Task<bool> TryInsert(PokerRoom room, Guid visitor, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnection(cancellationToken);
        await using var transaction = await PokerDatabase.BeginWrite(connection, cancellationToken);
        await using var insert = PokerDatabase.Command(connection, transaction, $"""
            INSERT INTO {database.RoomsTable} (code, state, next_presence_expiry)
            VALUES (@code, @state, @expiry)
            ON CONFLICT (code) DO NOTHING
            """);
        PokerDatabase.Add(insert, "code", room.Code);
        PokerDatabase.AddState(insert, JsonSerializer.Serialize(room));
        PokerDatabase.AddExpiry(insert, room.NextPresenceExpiry());

        if (await insert.ExecuteNonQueryAsync(cancellationToken) == 0) return false;

        await RecordVisitor(connection, transaction, visitor, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<T> Update<T>(
        string code, Func<PokerRoom?, RoomChange<T>> updateRoom, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnection(cancellationToken);
        await using var transaction = await PokerDatabase.BeginWrite(connection, cancellationToken);
        await using var select = PokerDatabase.Command(connection, transaction, $"""
            SELECT state
            FROM {database.RoomsTable}
            WHERE code = @code AND state IS NOT NULL
            {database.RoomLock}
            """);
        PokerDatabase.Add(select, "code", code.ToUpperInvariant());

        PokerRoom room;
        await using (var reader = await select.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken)) return updateRoom(null).Result;
            room = JsonSerializer.Deserialize<PokerRoom>(reader.GetString(0))!;
        }

        var change = updateRoom(room);
        if (change.Save)
        {
            var empty = room.Players.Count == 0;
            await using var update = PokerDatabase.Command(connection, transaction, $"""
                UPDATE {database.RoomsTable}
                SET state = @state, next_presence_expiry = @expiry,
                    player_sessions = player_sessions + @sessions,
                    rounds_revealed = rounds_revealed + @rounds, votes_revealed = votes_revealed + @votes
                WHERE code = @code
                """);
            PokerDatabase.Add(update, "code", room.Code);
            PokerDatabase.AddState(update, empty ? null : JsonSerializer.Serialize(room));
            PokerDatabase.AddExpiry(update, empty ? null : room.NextPresenceExpiry());
            PokerDatabase.Add(update, "sessions", change.NewVisitor.HasValue ? 1 : 0);
            PokerDatabase.Add(update, "rounds", change.RoundsRevealed);
            PokerDatabase.Add(update, "votes", change.VotesRevealed);
            await update.ExecuteNonQueryAsync(cancellationToken);

            if (change.NewVisitor is { } visitor)
                await RecordVisitor(connection, transaction, visitor, cancellationToken);
            if (change.Duel is { } duel)
                await ArcadeStore.RecordDuel(database, connection, transaction, duel, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return change.Result;
    }

    public async Task<IReadOnlyList<string>> GetExpiredCodes(CancellationToken cancellationToken)
    {
        var dueRooms = new List<string>();
        await using (var connection = await database.OpenConnection(cancellationToken))
        {
            await using var command = PokerDatabase.Command(connection, null, $"""
                SELECT code FROM {database.RoomsTable} WHERE next_presence_expiry <= @expiry
                """);
            PokerDatabase.AddExpiry(command, DateTimeOffset.UtcNow);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) dueRooms.Add(reader.GetString(0));
        }

        return dueRooms;
    }

    public async Task<PokerMetrics> GetMetrics(CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnection(cancellationToken);
        await using var command = PokerDatabase.Command(connection, null, $"""
            SELECT count(*),
                   count(*) FILTER (WHERE state IS NOT NULL),
                   (SELECT count(*) FROM {database.VisitorsTable}),
                   coalesce(sum(player_sessions), 0),
                   coalesce(sum(rounds_revealed), 0),
                   coalesce(sum(votes_revealed), 0)
            FROM {database.RoomsTable}
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new PokerMetrics(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2),
            reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5));
    }

    private async Task RecordVisitor(DbConnection connection, DbTransaction transaction,
        Guid visitor, CancellationToken cancellationToken)
    {
        await using var command = PokerDatabase.Command(connection, transaction, $"""
            INSERT INTO {database.VisitorsTable} (visitor_id) VALUES (@visitor) ON CONFLICT DO NOTHING
            """);
        PokerDatabase.AddVisitor(command, visitor);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
