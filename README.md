# DevZhuk Tools API

The ASP.NET Core 11 API stores Planning Poker rooms and usage metrics in PostgreSQL or SQLite. Swagger is available at `/swagger` during local development.

Open `DevZhuk.Tools.sln` at the repository root. The API project owns HTTP endpoints and authentication. Application coordinates room changes, Domain owns seats and game state, and Infrastructure persists room snapshots and metrics.

## Storage providers

`Poker__StorageProvider=Postgres` selects PostgreSQL and is the default when the setting is absent. `Poker__StorageProvider=Sqlite` selects a SQLite file. Both providers use the same API, room rules, and dashboard metrics. Each provider has separate data. Switching the setting does not copy rooms or history between databases.

To try SQLite locally, from the API repository:

```powershell
$env:Admin__Password = Read-Host 'Local metrics password' -MaskInput
dotnet run --project src/DevZhuk.Tools.Api/DevZhuk.Tools.Api.csproj --launch-profile sqlite
```

The SQLite profile listens on `http://localhost:5081` and uses the existing `DevZhuk.API/data/poker.db` and its keys when upgrading an existing development checkout. New checkouts create `src/DevZhuk.Tools.Api/data/poker.db`. Start the React frontend with `POKER_PROXY_TARGET=http://localhost:5081` in its environment. SQLite requires no PostgreSQL settings. Set `Poker__SqlitePath` to choose another file location. Relative paths resolve from the API content root. The selected provider and file path are logged at startup.

SQLite stores the Data Protection keys in a `keys/` directory beside the database so visitor cookies and resumable room tokens survive app restarts and deployment directory changes. Keep that directory with the database and restrict access to both. Back up the database and keys using a consistent SQLite backup or while the API is stopped.

For App Service, set `Poker__StorageProvider=Sqlite`, `Poker__SqlitePath=/home/data/poker.db`, and `WEBSITES_ENABLE_APP_SERVICE_STORAGE=true`. Keep the file and keys outside the deployed application directory. SQLite uses immediate write transactions, a ten-second lock timeout, and DELETE journaling. Use one API instance for this configuration.

Verified on the live Azure App Service on 2026-11-24. A four-player room on the persistent CIFS share retained its story, votes, chip state, dashboard counts, visitor cookies, and original player tokens after a clean ZIP redeployment and API process restart. A second round with concurrent votes passed after redeployment. The database is `/home/data/poker.db` and the session key ring is `/home/data/keys/`. Verification deployments were `3ed9f277-fc89-40fb-aae3-332e945143d7` and `91288ac5-7973-4c04-bfe5-4d4f05797901`. This verifies the tested single-instance setup; additional instances and higher write loads require separate concurrency testing.

Run the shared storage regression against either provider using a local test API:

```powershell
$env:POKER_TEST_API_URL = 'http://127.0.0.1:5081'
$env:POKER_TEST_ADMIN_PASSWORD = Read-Host 'Local metrics password' -MaskInput
node tests/storage.cjs
node tests/room-rejoin.cjs
```

The tests create their own rooms and release their seats afterward. Run them against a dedicated test database to keep their usage counts out of your dashboard.

## Local development

Use PostgreSQL 17 and the .NET SDK version in `global.json`. In `psql` as a database administrator, create the local database and application role, then apply the schema:

```text
CREATE DATABASE devzhuk;
CREATE ROLE devzhuk_app LOGIN;
\password devzhuk_app
\connect devzhuk
\i db/planning-poker.sql
```

From the API repository, start the web server with these settings:

```powershell
$env:Postgres__Host = 'localhost'
$env:Postgres__SslMode = 'Disable'
$env:Postgres__Password = Read-Host 'Local PostgreSQL password' -MaskInput
$env:Admin__Password = Read-Host 'Local metrics password' -MaskInput
$env:Poker__AllowedOrigin = 'http://localhost:3000'
dotnet run --project src/DevZhuk.Tools.Api/DevZhuk.Tools.Api.csproj --launch-profile http
```

The defaults for the database and login are `devzhuk` and `devzhuk_app`. Configure a different port with `Postgres__Port`. `Postgres__SslMode` applies only in Development.

The poker API is under `/api/poker/rooms`. Players join using a room code and receive a bearer token for their seat. A close signal releases the seat after an eight-second grace period. If the browser cannot send the signal, the API expires the seat within roughly three minutes of its last heartbeat. The next player becomes host if the current host leaves. A room closes when its last seat goes away and its counts remain available.

Rejoining from the same browser profile resumes the existing seat, token, vote, and host role. Display names are not identities: different browser profiles may use the same name. Rejoins do not increase player-session metrics, and an existing player can resume even when the room is full. An explicit leave releases the seat across that user's tabs.

Run the room-entry regression against a local API and test database with `POKER_TEST_API_URL` and `POKER_TEST_ADMIN_PASSWORD` set, using `node tests/room-rejoin.cjs`. The test refuses non-local servers and removes its test seats afterward.

The dashboard at [devzhuk.com/dashboard](https://devzhuk.com/dashboard) reads `/api/admin/metrics` server-side. The metrics API uses HTTP Basic authentication with username `admin` and the configured metrics password. Unique users count participating browser profiles identified by a signed API cookie.

## Azure deployment

The live API at `api.devzhuk.com` uses SQLite with the settings below. The PostgreSQL server was retired on 2026-11-24 after migrating finance and verifying both applications. PostgreSQL remains an optional local storage provider.

| App setting | Value |
| --- | --- |
| `Poker__StorageProvider` | `Sqlite` |
| `Poker__SqlitePath` | `/home/data/poker.db` |
| `WEBSITES_ENABLE_APP_SERVICE_STORAGE` | `true` |
| `Admin__Password` | `@Microsoft.KeyVault(SecretUri=https://devzhuk-db-kv.vault.azure.net/secrets/site-access-password)` |
| `Poker__AllowedOrigins` | `https://tools.devzhuk.com,https://devzhuk.com` |

To rotate the metrics password, create a new version of `site-access-password` in Key Vault. Refresh the Key Vault references on both the API and the DevZhuk frontend and restart them so each reads the new password. Then check the dashboard from the private workspace. The tools frontend is public.
