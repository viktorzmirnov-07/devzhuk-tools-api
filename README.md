# DevZhuk Tools API

The ASP.NET Core API powers multiplayer [Planning Poker](https://tools.devzhuk.com/#poker) for DevZhuk Tools. It manages rooms, voting rounds, player appearances, arcade records and authenticated usage metrics. It supports SQLite and PostgreSQL.

[Frontend repository](https://github.com/viktorzmirnov-07/devzhuk-tools-frontend)

## How it fits together

![Request flow from the Planning Poker browser and metrics dashboard through the ASP.NET Core API, application and domain logic, and SQLite or PostgreSQL](docs/images/planning-poker-architecture.png)

Open `DevZhuk.Tools.sln` at the repository root. The API owns HTTP endpoints and authentication. The application layer coordinates room changes and metrics. The domain owns seats and game rules. Infrastructure persists room snapshots and usage counts.

## Quick start with SQLite

Install the .NET SDK specified in `global.json`. Run the following from the API repository in PowerShell 7.

```powershell
$env:Admin__Password = Read-Host 'Local metrics password' -MaskInput
dotnet run --project src/DevZhuk.Tools.Api/DevZhuk.Tools.Api.csproj --launch-profile sqlite
```

Open [Swagger](http://localhost:5081/swagger) to explore the local endpoints. The SQLite profile listens on port `5081`. Start the React frontend with `POKER_PROXY_TARGET=http://localhost:5081`.

New checkouts create `src/DevZhuk.Tools.Api/data/poker.db`. Development checkouts upgrading from the previous layout reuse `DevZhuk.API/data/poker.db` and its session keys when present. Set `Poker__SqlitePath` to choose another file. Relative paths resolve from the API content root. The API logs its provider and SQLite file path at startup.

## Storage providers

| Provider | Setting | Typical use |
| --- | --- | --- |
| SQLite | `Poker__StorageProvider=Sqlite` | Local development and single-instance deployments. |
| PostgreSQL | `Poker__StorageProvider=Postgres` | Projects using a PostgreSQL database. This is the default without a provider setting. |

Both providers implement the same room rules and metrics. Each keeps its own data. Changing the provider setting does not copy rooms or history between databases.

SQLite keeps the ASP.NET Core Data Protection keys in a `keys/` directory beside the database. Keep the directory with the database so visitor cookies and resumable seat tokens survive restarts and deployment directory changes. Restrict access to both. Back up the database and keys while the API is stopped or use a consistent SQLite backup procedure.

### Run PostgreSQL locally

Use PostgreSQL 17. In `psql` as a database administrator, create the local database and role, then apply the schema.

```text
CREATE DATABASE devzhuk;
CREATE ROLE devzhuk_app LOGIN;
\password devzhuk_app
\connect devzhuk
\i db/planning-poker.sql
```

Start the server from the API repository.

```powershell
$env:Postgres__Host = 'localhost'
$env:Postgres__SslMode = 'Disable'
$env:Postgres__Password = Read-Host 'Local PostgreSQL password' -MaskInput
$env:Admin__Password = Read-Host 'Local metrics password' -MaskInput
$env:Poker__AllowedOrigin = 'http://localhost:3000'
dotnet run --project src/DevZhuk.Tools.Api/DevZhuk.Tools.Api.csproj --launch-profile http
```

This profile listens on port `5078`. The defaults for the database and login are `devzhuk` and `devzhuk_app`. Set `Postgres__Port` to use a different port. `Postgres__SslMode` applies only in Development.

## Rooms and metrics

- **Room API.** Create and join rooms under `/api/poker/rooms`. Joining returns a bearer token tied to the player’s seat. The host manages the current story, reveals estimates, and starts the next round.
- **Session recovery.** Rejoining in the same browser profile resumes the seat, token, vote, and host role, including when a room is full. Names are display labels, so two browser profiles can use the same name. Rejoining does not increase the player-session count.
- **Presence.** A browser close signal starts an eight-second grace period. When the signal cannot be sent, the API expires the seat within roughly three minutes of its last heartbeat. An explicit leave releases the seat across that player’s tabs. If the host leaves, the next player becomes host. The room closes after its last seat leaves, and its counts stay available.
- **Metrics API.** `/api/admin/metrics` uses HTTP Basic authentication with username `admin` and the configured metrics password. The [DevZhuk dashboard](https://devzhuk.com/dashboard) reads the endpoint server-side. The unique-user count reflects participating browser profiles identified by a signed API cookie.

## Arcade games and records

Each browser starts with a private arcade profile that follows the player across rooms. Arcade requests under `/api/poker/rooms/{code}/arcade` require both the room token and the matching visitor cookie.

| Game | What the API tracks | Public ranking |
| --- | --- | --- |
| Snake and Brass Blocks | Personal best for each game | Highest score |
| Tic-tac-toe | Wins, draws and losses | Most wins |

Tic-tac-toe pairs players in join order. Several pairs can play in the same room. The leaderboard shows up to 25 players per game across all rooms. Choosing a public alias opts a player into all three rankings. Removing the alias hides the record and keeps the scores.

The server replays up to 32,768 inputs to verify a new solo best and stores just the score. This checks game rules, though it cannot distinguish a copied run from a human replay. The final Tic-tac-toe move and both records commit together. Games between devices linked to the same profile are unranked.

Players can create a private code to link devices. Store it like a password. The database holds only its hash. Replacing a code invalidates it for future links and keeps existing devices connected. Restoring a profile changes the arcade record used by that browser across rooms. Poker seats and votes stay separate.

SQLite adds the tables at startup. On PostgreSQL, apply `db/planning-poker.sql` as the schema owner before starting the updated API.

## Test storage, rejoining and arcade records

Run the integration tests against a local API and a dedicated test database. They create their own rooms and release their seats. The first two suites together use the 60 room entries allowed per minute. Wait a minute before running the arcade suite against the same server.

```powershell
$env:POKER_TEST_API_URL = 'http://127.0.0.1:5081'
$env:POKER_TEST_ADMIN_PASSWORD = Read-Host 'Local metrics password' -MaskInput
node tests/storage.cjs
node tests/room-rejoin.cjs
Start-Sleep -Seconds 60
node tests/arcade.cjs
```

## Azure deployment

Use a persistent directory outside the deployed application and configure a single App Service instance for SQLite. The tested single-instance App Service setup sustained concurrent voting and retained room state, metrics, visitor cookies, and original seat tokens after redeployment and restart. Additional instances and higher write loads need their own concurrency testing.

| App setting | Example |
| --- | --- |
| `Poker__StorageProvider` | `Sqlite` |
| `Poker__SqlitePath` | `/home/data/poker.db` |
| `WEBSITES_ENABLE_APP_SERVICE_STORAGE` | `true` |
| `Admin__Password` | `@Microsoft.KeyVault(SecretUri=https://<vault>.vault.azure.net/secrets/<metrics-password>)` |
| `Poker__AllowedOrigins` | `https://tools.devzhuk.com,https://devzhuk.com` |

Keep the key ring alongside the database under `/home/data/keys/` when using the example path. SQLite uses immediate write transactions, a ten-second lock timeout, and DELETE journaling.

To rotate the metrics password, create a new version of the configured Key Vault secret. Refresh the references on the API and the dashboard frontend, restart them, then verify dashboard access.
