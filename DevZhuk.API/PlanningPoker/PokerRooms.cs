using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace DevZhuk.API.PlanningPoker;

public sealed class PokerRooms(NpgsqlDataSource dataSource, PokerVisitor visitors)
{
    internal async Task<JoinedRoom> Create(
        string name, string gameName, string[] deck, bool autoReveal, Guid visitor, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        while (true)
        {
            var room = new PokerRoom
            {
                Code = RandomNumberGenerator.GetHexString(10),
                GameName = gameName,
                Deck = deck,
                AutoReveal = autoReveal
            };
            var joined = room.Join(name, visitor, visitors.ProtectSession);
            await using var insert = new NpgsqlCommand("""
                INSERT INTO planning_poker.rooms (code, state, next_presence_expiry)
                VALUES (@code, @state, @expiry)
                ON CONFLICT (code) DO NOTHING
                """, connection, transaction);
            insert.Parameters.AddWithValue("code", room.Code);
            insert.Parameters.AddWithValue("state", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(room));
            insert.Parameters.AddWithValue("expiry", room.NextPresenceExpiry());

            if (await insert.ExecuteNonQueryAsync(cancellationToken) == 0) continue;

            await RecordVisitor(connection, transaction, visitor, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return joined;
        }
    }

    internal async Task<T> Access<T>(
        string code, Func<PokerRoom?, T> operation, CancellationToken cancellationToken, Guid? joiningVisitor = null)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var select = new NpgsqlCommand("""
            SELECT state
            FROM planning_poker.rooms
            WHERE code = @code AND state IS NOT NULL
            FOR UPDATE
            """, connection, transaction);
        select.Parameters.AddWithValue("code", code.ToUpperInvariant());

        PokerRoom room;
        await using (var reader = await select.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken)) return operation(null);
            room = JsonSerializer.Deserialize<PokerRoom>(reader.GetString(0))!;
        }

        var previousVersion = room.Version;
        room.RemoveInactivePlayers();
        var playersAfterPruning = room.Players.Count;
        var previouslyRevealed = room.Revealed;
        var result = operation(room.Players.Count == 0 ? null : room);

        if (room.Version != previousVersion || room.PresenceChanged)
        {
            var revealed = !previouslyRevealed && room.Revealed;
            var joined = joiningVisitor.HasValue && room.Players.Count > playersAfterPruning;
            var empty = room.Players.Count == 0;
            await using var update = new NpgsqlCommand("""
                UPDATE planning_poker.rooms
                SET state = @state, next_presence_expiry = @expiry,
                    player_sessions = player_sessions + @sessions,
                    rounds_revealed = rounds_revealed + @rounds, votes_revealed = votes_revealed + @votes
                WHERE code = @code
                """, connection, transaction);
            update.Parameters.AddWithValue("code", room.Code);
            update.Parameters.AddWithValue("state", NpgsqlDbType.Jsonb, empty ? DBNull.Value : JsonSerializer.Serialize(room));
            update.Parameters.AddWithValue("expiry", NpgsqlDbType.TimestampTz, empty ? DBNull.Value : room.NextPresenceExpiry());
            update.Parameters.AddWithValue("sessions", joined ? 1 : 0);
            update.Parameters.AddWithValue("rounds", revealed ? 1 : 0);
            update.Parameters.AddWithValue("votes", revealed ? room.Players.Count(p => p.Vote is not null) : 0);
            await update.ExecuteNonQueryAsync(cancellationToken);

            if (joined && joiningVisitor is { } visitor)
                await RecordVisitor(connection, transaction, visitor, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    internal async Task RemoveInactivePlayers(CancellationToken cancellationToken)
    {
        var dueRooms = new List<string>();
        await using (var command = dataSource.CreateCommand("""
            SELECT code FROM planning_poker.rooms WHERE next_presence_expiry <= statement_timestamp()
            """))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
                dueRooms.Add(reader.GetString(0));
        }

        foreach (var code in dueRooms)
            await Access<object?>(code, _ => null, cancellationToken);
    }

    internal async Task<PokerMetrics> GetMetrics(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT count(*),
                   count(*) FILTER (WHERE state IS NOT NULL),
                   (SELECT count(*) FROM planning_poker.visitors),
                   coalesce(sum(player_sessions), 0),
                   coalesce(sum(rounds_revealed), 0),
                   coalesce(sum(votes_revealed), 0)
            FROM planning_poker.rooms
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new PokerMetrics(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2),
            reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5));
    }

    private static async Task RecordVisitor(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid visitor, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO planning_poker.visitors (visitor_id) VALUES (@visitor) ON CONFLICT DO NOTHING
            """, connection, transaction);
        command.Parameters.AddWithValue("visitor", visitor);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

internal sealed record PokerMetrics(long RoomsCreated, long ActiveRooms, long UniqueUsers,
    long PlayerSessions, long RoundsRevealed, long VotesRevealed);
