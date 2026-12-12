using System.Data.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using DevZhuk.Tools.Infrastructure.Configuration;
using Microsoft.Data.Sqlite;
using Npgsql;
using NpgsqlTypes;

namespace DevZhuk.Tools.Infrastructure.PlanningPoker;

public sealed class PokerDatabase : IAsyncDisposable
{
    private readonly NpgsqlDataSource? postgres;
    private readonly string? sqliteConnectionString;

    public string Provider { get; }
    public string? FilePath { get; }
    internal string RoomsTable => postgres is null ? "poker_rooms" : "planning_poker.rooms";
    internal string VisitorsTable => postgres is null ? "poker_visitors" : "planning_poker.visitors";
    internal string Profiles => postgres is null ? "poker_arcade_profiles" : "planning_poker.arcade_profiles";
    internal string Devices => postgres is null ? "poker_arcade_devices" : "planning_poker.arcade_devices";
    internal string RoomLock => postgres is null ? "" : "FOR UPDATE";

    public PokerDatabase(IConfiguration config, IHostEnvironment environment)
    {
        Provider = config["Poker:StorageProvider"] ?? "Postgres";
        if (UsesSqlite(config))
        {
            FilePath = SqlitePath(config, environment);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            sqliteConnectionString = new SqliteConnectionStringBuilder
            {
                DataSource = FilePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Private,
                DefaultTimeout = 10
            }.ToString();
            InitializeSqlite();
        }
        else if (Provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
        {
            var connection = new NpgsqlConnectionStringBuilder
            {
                Host = config["Postgres:Host"] ?? throw new InvalidOperationException("Configure Postgres:Host."),
                Port = config.GetValue("Postgres:Port", 5432),
                Database = config["Postgres:Database"] ?? "devzhuk",
                Username = config["Postgres:Username"] ?? "devzhuk_app",
                Password = Secrets.Required(config, "Postgres:Password"),
                SslMode = environment.IsDevelopment()
                    ? config.GetValue("Postgres:SslMode", SslMode.VerifyFull) : SslMode.VerifyFull,
                MaxPoolSize = 20,
                Timeout = 5
            };
            postgres = NpgsqlDataSource.Create(connection.ConnectionString);
        }
        else
        {
            throw new InvalidOperationException("Poker:StorageProvider must be Postgres or Sqlite.");
        }
    }

    public static bool UsesSqlite(IConfiguration config) =>
        string.Equals(config["Poker:StorageProvider"], "Sqlite", StringComparison.OrdinalIgnoreCase);

    public static string SqlitePath(IConfiguration config, IHostEnvironment environment)
    {
        if (config["Poker:SqlitePath"] is { Length: > 0 } configured)
            return Path.GetFullPath(configured, environment.ContentRootPath);

        // Existing developer checkouts keep their room database and adjacent session-protection keys.
        if (environment.IsDevelopment())
        {
            var repository = Path.GetFullPath("../..", environment.ContentRootPath);
            var previous = Path.Combine(repository, "DevZhuk.API", "data", "poker.db");
            if (File.Exists(Path.Combine(repository, "DevZhuk.Tools.sln")) && File.Exists(previous))
                return previous;
        }
        return Path.Combine(environment.ContentRootPath, "data", "poker.db");
    }

    internal async ValueTask<DbConnection> OpenConnection(CancellationToken cancellationToken)
    {
        if (postgres is not null) return await postgres.OpenConnectionAsync(cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        var connection = new SqliteConnection(sqliteConnectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    internal static ValueTask<DbTransaction> BeginWrite(DbConnection connection, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // SQLite locks before reading so concurrent requests cannot overwrite the same room.
        if (connection is SqliteConnection sqlite)
            return ValueTask.FromResult<DbTransaction>(sqlite.BeginTransaction(deferred: false));

        return connection.BeginTransactionAsync(cancellationToken);
    }

    internal static DbCommand Command(DbConnection connection, DbTransaction? transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    internal static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    internal static void AddState(DbCommand command, string? state)
    {
        if (command is NpgsqlCommand postgres)
            postgres.Parameters.AddWithValue("state", NpgsqlDbType.Jsonb, (object?)state ?? DBNull.Value);
        else
            Add(command, "state", (object?)state ?? DBNull.Value);
    }

    internal static void AddExpiry(DbCommand command, DateTimeOffset? expiry)
    {
        if (command is NpgsqlCommand postgres)
            postgres.Parameters.AddWithValue("expiry", NpgsqlDbType.TimestampTz, (object?)expiry ?? DBNull.Value);
        else
            Add(command, "expiry", (object?)expiry?.ToUnixTimeMilliseconds() ?? DBNull.Value);
    }

    internal static void AddVisitor(DbCommand command, Guid visitor) =>
        Add(command, "visitor", command is NpgsqlCommand ? visitor : visitor.ToString("D"));

    private void InitializeSqlite()
    {
        using var connection = new SqliteConnection(sqliteConnectionString);
        connection.Open();
        // Rollback journaling avoids WAL's shared-memory requirement on mounted storage.
        using (var journal = connection.CreateCommand())
        {
            journal.CommandText = "PRAGMA journal_mode = DELETE";
            journal.ExecuteScalar();
        }
        using var transaction = connection.BeginTransaction();
        using var schema = Command(connection, transaction, """
            CREATE TABLE IF NOT EXISTS poker_rooms (
                code TEXT PRIMARY KEY CHECK (length(code) = 10 AND code NOT GLOB '*[^0-9A-F]*'),
                state TEXT,
                next_presence_expiry INTEGER,
                player_sessions INTEGER NOT NULL DEFAULT 1,
                rounds_revealed INTEGER NOT NULL DEFAULT 0,
                votes_revealed INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS poker_rooms_active_expiry
                ON poker_rooms(next_presence_expiry) WHERE next_presence_expiry IS NOT NULL;
            CREATE TABLE IF NOT EXISTS poker_visitors (visitor_id TEXT PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS poker_arcade_profiles (
                profile_id text PRIMARY KEY,
                alias text,
                alias_key text UNIQUE,
                code_hash text UNIQUE,
                snake integer NOT NULL DEFAULT 0,
                blocks integer NOT NULL DEFAULT 0,
                wins integer NOT NULL DEFAULT 0,
                draws integer NOT NULL DEFAULT 0,
                losses integer NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS poker_arcade_devices (
                visitor_id text PRIMARY KEY,
                profile_id text NOT NULL REFERENCES poker_arcade_profiles(profile_id)
            );
            CREATE INDEX IF NOT EXISTS arcade_top_snake ON poker_arcade_profiles (snake DESC, alias_key)
                WHERE alias IS NOT NULL AND snake > 0;
            CREATE INDEX IF NOT EXISTS arcade_top_blocks ON poker_arcade_profiles (blocks DESC, alias_key)
                WHERE alias IS NOT NULL AND blocks > 0;
            CREATE INDEX IF NOT EXISTS arcade_top_wins ON poker_arcade_profiles (wins DESC, alias_key)
                WHERE alias IS NOT NULL AND (wins > 0 OR draws > 0 OR losses > 0);
            """);
        schema.ExecuteNonQuery();
        transaction.Commit();
    }

    public ValueTask DisposeAsync() => postgres?.DisposeAsync() ?? ValueTask.CompletedTask;
}
