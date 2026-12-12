using System.Data.Common;
using System.Security.Cryptography;
using DevZhuk.Tools.Application.PlanningPoker;
using Microsoft.Data.Sqlite;
using Npgsql;
using static DevZhuk.Tools.Infrastructure.PlanningPoker.PokerDatabase;

namespace DevZhuk.Tools.Infrastructure.PlanningPoker;

public sealed class ArcadeStore(PokerDatabase db) : IArcadeStore
{
    // A profile key can detect a stale browser tab, but never authorizes access.
    // The device is determined from the protected poker visitor cookie.
    private static async Task<string> Resolve(PokerDatabase db, DbConnection connection, DbTransaction? tx,
        Guid visitor, CancellationToken ct)
    {
        async Task<string?> Lookup()
        {
            await using var find = Command(connection, tx, $"""
                SELECT profile_id FROM {db.Devices} WHERE visitor_id = @visitor
                {(tx is null ? "" : db.RoomLock)}
                """);
            AddVisitor(find, visitor);
            return await find.ExecuteScalarAsync(ct) as string;
        }

        if (await Lookup() is { } known) return known;
        var key = Convert.ToHexString(SHA256.HashData(visitor.ToByteArray()));
        if (tx is null) return key;
        await using var create = Command(connection, tx, $"""
            INSERT INTO {db.Profiles} (profile_id) VALUES (@id) ON CONFLICT DO NOTHING
            """);
        Add(create, "id", key);
        await create.ExecuteNonQueryAsync(ct);
        await using var link = Command(connection, tx, $"""
            INSERT INTO {db.Devices} (visitor_id, profile_id) VALUES (@visitor, @id) ON CONFLICT DO NOTHING
            """);
        AddVisitor(link, visitor);
        Add(link, "id", key);
        return await link.ExecuteNonQueryAsync(ct) == 1 ? key : (await Lookup())!;
    }

    private static string Metric(string game) => game switch
    {
        "snake" => "snake",
        "blocks" => "blocks",
        "tic-tac-toe" => "wins",
        _ => throw new ArgumentOutOfRangeException(nameof(game))
    };

    public async Task<ArcadeBoard> Read(Guid visitor, string game, CancellationToken ct)
    {
        await using var connection = await db.OpenConnection(ct);
        var key = await Resolve(db, connection, null, visitor, ct);
        var metric = Metric(game);
        var duel = game == "tic-tac-toe";
        var qualified = duel ? "(wins > 0 OR draws > 0 OR losses > 0)" : $"{metric} > 0";
        var profile = new ArcadeProfile(key, null, false, 0, 0, 0, 0, 0);
        int? rank = null;
        int score = 0;
        await using var mine = Command(connection, null, $"""
            SELECT alias, code_hash IS NOT NULL, snake, blocks, wins, draws, losses, {metric},
                   CASE WHEN alias IS NOT NULL AND {qualified} THEN
                     (SELECT COUNT(*) + 1 FROM {db.Profiles} p WHERE p.alias IS NOT NULL AND p.{metric} > me.{metric})
                   END
            FROM {db.Profiles} me WHERE profile_id = @id
            """);
        Add(mine, "id", key);
        await using (var row = await mine.ExecuteReaderAsync(ct))
        {
            if (await row.ReadAsync(ct))
            {
                profile = new(key, row.IsDBNull(0) ? null : row.GetString(0), row.GetBoolean(1),
                    row.GetInt32(2), row.GetInt32(3), row.GetInt32(4), row.GetInt32(5), row.GetInt32(6));
                score = row.GetInt32(7);
                rank = row.IsDBNull(8) ? null : checked((int)row.GetInt64(8));
            }
        }

        ArcadeRecord Record(int? place, string? alias, int points, int wins, int draws, int losses, bool isMe) =>
            new(place, alias, points, duel ? wins : 0, duel ? draws : 0, duel ? losses : 0, isMe);
        var personal = Record(rank, profile.Alias, score, profile.Wins, profile.Draws, profile.Losses, true);
        List<ArcadeRecord> leaders = [];
        await using var top = Command(connection, null, $"""
            SELECT alias, {metric}, wins, draws, losses, profile_id = @id
            FROM {db.Profiles} WHERE alias IS NOT NULL AND {qualified}
            ORDER BY {metric} DESC, alias_key LIMIT 25
            """);
        Add(top, "id", key);
        await using var reader = await top.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var points = reader.GetInt32(1);
            var place = leaders.Count > 0 && leaders[^1].Score == points ? leaders[^1].Rank : leaders.Count + 1;
            leaders.Add(Record(place, reader.GetString(0), points, reader.GetInt32(2),
                reader.GetInt32(3), reader.GetInt32(4), reader.GetBoolean(5)));
        }
        return new(profile, personal, leaders);
    }

    private async Task<ArcadeChange> Write(Guid visitor, string key, CancellationToken ct,
        Func<DbConnection, DbTransaction, Task<ArcadeChange>> write)
    {
        await using var connection = await db.OpenConnection(ct);
        await using var tx = await BeginWrite(connection, ct);
        if (await Resolve(db, connection, tx, visitor, ct) != key) return ArcadeChange.ProfileChanged;
        var result = await write(connection, tx);
        if (result == ArcadeChange.Saved) await tx.CommitAsync(ct);
        return result;
    }

    public Task<ArcadeChange> SaveBest(Guid visitor, string key, string game, int score, CancellationToken ct) =>
        Write(visitor, key, ct, async (connection, tx) =>
        {
            var metric = game is "snake" or "blocks" ? Metric(game) : throw new ArgumentOutOfRangeException(nameof(game));
            await using var update = Command(connection, tx, $"""
                UPDATE {db.Profiles} SET {metric} = @score WHERE profile_id = @id AND {metric} < @score
                """);
            Add(update, "id", key);
            Add(update, "score", score);
            await update.ExecuteNonQueryAsync(ct);
            return ArcadeChange.Saved;
        });

    public Task<ArcadeChange> Publish(Guid visitor, string key, string? alias, CancellationToken ct) =>
        Write(visitor, key, ct, async (connection, tx) =>
        {
            await using var update = Command(connection, tx, $"""
                UPDATE {db.Profiles} SET alias = @alias, alias_key = @normalized WHERE profile_id = @id
                """);
            Add(update, "id", key);
            Add(update, "alias", (object?)alias ?? DBNull.Value);
            Add(update, "normalized", (object?)alias?.ToUpperInvariant() ?? DBNull.Value);
            try { await update.ExecuteNonQueryAsync(ct); }
            catch (DbException ex) when (ex is PostgresException { SqlState: "23505" } or
                SqliteException { SqliteExtendedErrorCode: 2067 }) { return ArcadeChange.AliasTaken; }
            return ArcadeChange.Saved;
        });

    public Task<ArcadeChange> SetCode(Guid visitor, string key, string hash, CancellationToken ct) =>
        Write(visitor, key, ct, async (connection, tx) =>
        {
            await using var update = Command(connection, tx,
                $"UPDATE {db.Profiles} SET code_hash = @hash WHERE profile_id = @id");
            Add(update, "id", key);
            Add(update, "hash", hash);
            await update.ExecuteNonQueryAsync(ct);
            return ArcadeChange.Saved;
        });

    public Task<ArcadeChange> Restore(Guid visitor, string key, string hash, CancellationToken ct) =>
        Write(visitor, key, ct, async (connection, tx) =>
        {
            await using var find = Command(connection, tx,
                $"SELECT profile_id FROM {db.Profiles} WHERE code_hash = @hash");
            Add(find, "hash", hash);
            if (await find.ExecuteScalarAsync(ct) is not string target) return ArcadeChange.InvalidCode;
            if (target == key) return ArcadeChange.Saved;

            await using var check = Command(connection, tx, $"""
                SELECT code_hash IS NULL AND (alias IS NOT NULL OR snake > 0 OR blocks > 0 OR wins > 0 OR draws > 0 OR losses > 0)
                FROM {db.Profiles} WHERE profile_id = @id {db.RoomLock}
                """);
            Add(check, "id", key);
            if (Convert.ToBoolean(await check.ExecuteScalarAsync(ct))) return ArcadeChange.NeedsBackup;
            await using var link = Command(connection, tx,
                $"UPDATE {db.Devices} SET profile_id = @id WHERE visitor_id = @visitor");
            AddVisitor(link, visitor);
            Add(link, "id", target);
            await link.ExecuteNonQueryAsync(ct);
            return ArcadeChange.Saved;
        });

    // Count the result and save the decisive move in one transaction. Consistent
    // lock order also covers two simultaneous matches involving linked devices.
    internal static async Task RecordDuel(PokerDatabase db, DbConnection connection, DbTransaction tx,
        ArcadeDuel game, CancellationToken ct)
    {
        var visitors = new[] { game.X, game.O }.Order().ToArray();
        var first = await Resolve(db, connection, tx, visitors[0], ct);
        var second = await Resolve(db, connection, tx, visitors[1], ct);
        if (first == second) return;
        var x = game.X == visitors[0] ? first : second;
        foreach (var id in new[] { first, second }.Order(StringComparer.Ordinal))
        {
            var column = game.Result == "draw" ? "draws" : (game.Result == "X") == (id == x) ? "wins" : "losses";
            await using var update = Command(connection, tx,
                $"UPDATE {db.Profiles} SET {column} = {column} + 1 WHERE profile_id = @id");
            Add(update, "id", id);
            await update.ExecuteNonQueryAsync(ct);
        }
    }
}
