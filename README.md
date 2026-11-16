# DevZhuk Tools API

The ASP.NET Core 11 API stores Planning Poker rooms and usage metrics in PostgreSQL. It uses a dedicated runtime database role and verifies the database server certificate in production. Swagger is available at `/swagger` during local development.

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
dotnet run --project DevZhuk.API/DevZhuk.API.csproj --launch-profile http
```

The defaults for the database and login are `devzhuk` and `devzhuk_app`. Configure a different port with `Postgres__Port`. `Postgres__SslMode` applies only in Development.

The poker API is under `/api/poker/rooms`. Players join using a room code and receive a bearer token for their seat. A close signal releases the seat after an eight-second grace period. If the browser cannot send the signal, the API expires the seat within roughly three minutes of its last heartbeat. The next player becomes host if the current host leaves. A room closes when its last seat goes away and its counts remain available.

Rejoining from the same browser profile resumes the existing seat, token, vote, and host role. Display names are not identities: different browser profiles may use the same name. Rejoins do not increase player-session metrics, and an existing player can resume even when the room is full. An explicit leave releases the seat across that user's tabs.

Run the room-entry regression against a local API and test database with `POKER_TEST_API_URL` and `POKER_TEST_ADMIN_PASSWORD` set, using `node tests/room-rejoin.cjs`. The test refuses non-local servers and removes its test seats afterward.

The dashboard at [devzhuk.com/dashboard](https://devzhuk.com/dashboard) reads `/api/admin/metrics` server-side. The metrics API uses HTTP Basic authentication with username `admin` and the configured metrics password. Unique users count participating browser profiles identified by a signed API cookie.

## Azure setup for a future deployment

1. From a network that can reach the private server, connect to the existing `devzhuk` database as a PostgreSQL administrator. Create the `devzhuk_app` login and set its password to the value of the `poker-db-password` secret in `devzhuk-db-kv`. Apply `db/planning-poker.sql` as the administrator. The app's managed identity reads the application and metrics secrets. The runtime login has data access to the poker tables.
2. Configure the API App Service settings below and verify both Key Vault references resolve. Keep the API on `api.devzhuk.com`. Follow the [App Service Key Vault reference documentation](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references) for reference refresh and VNet routing.

| App setting | Value |
| --- | --- |
| `Postgres__Host` | `devzhuk-postgres.postgres.database.azure.com` |
| `Postgres__Database` | `devzhuk` |
| `Postgres__Username` | `devzhuk_app` |
| `Postgres__Password` | `@Microsoft.KeyVault(SecretUri=https://devzhuk-db-kv.vault.azure.net/secrets/poker-db-password)` |
| `Admin__Password` | `@Microsoft.KeyVault(SecretUri=https://devzhuk-db-kv.vault.azure.net/secrets/site-access-password)` |
| `Poker__AllowedOrigins` | `https://tools.devzhuk.com,https://devzhuk.com` |

To rotate the metrics password, create a new version of `site-access-password` in Key Vault. Refresh the Key Vault references on both the API and the DevZhuk frontend and restart them so each reads the new password. Then check the dashboard from the private workspace. The tools frontend is public.
