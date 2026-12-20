<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/assets/mark-dark.svg">
    <img alt="" src=".github/assets/mark-light.svg" width="96" height="96">
  </picture>
</p>

# Game Service

Turn-based game session orchestrator for the Turn-Based Game Platform. Owns the `GameSession` stateful process with a pluggable game-processor architecture.

## Stack

- **Runtime:** .NET 10, C# 14, ASP.NET Core Minimal APIs
- **Database:** PostgreSQL 18; 17 at least — the built-in `C.UTF-8` collation (EF Core 10.0, Npgsql), xmin concurrency
- **Messaging:** MassTransit 8.3, RabbitMQ (Outbox pattern via EF Core interceptor)
- **Cache:** Redis (a game session, read through)
- **Validation:** FluentValidation 12.2
- **CQRS:** MediatR 12.4.1
- **Logging:** Serilog (structured, English-only)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (PostgreSQL, Redis — the platform's `ServiceTestContainers`)

## Architecture

- **Orchestrator** (`GameSession`) — lifecycle, turn switching, history, rollback.
- **Game processors** (`IGameProcessor`) — pluggable game rules. Four ship today: `stub` (default, EndTurn / Finish only, no rules), `tictactoe` (move / win / draw), `battleship` (hidden state + server-validated setup phase, dynamic turn) and `reversi` (bracket-and-flip, auto-pass, disc majority). The invite's `ProposedConfig.gameType` selects the game.
- **Server-authoritative:** per-player views (`GetPlayerView` — hidden info stripped server-side), a generic `RequiresSetup`/`ApplySetup` setup phase, an explicit `GameOutcome` (Decided / Draw / Aborted + per-player Standing / Rank / Score), and typed per-game wire contracts (`Config` / `Setup` / `Move` / `View` + shared `CellCoord`). Config, setup, move, board and view cross every boundary as structured JSON (`JsonElement`) under the platform JSON policy. Errors follow the platform typed contract (RFC 7807 `ProblemDetails` with `errorCode` / `params` / `traceId`).
- **Realtime per-player push:** the start, every turn and an admin rollback publish an event carrying each participant's own view; the Notification Service routes each view to that player.

## Settings

`appsettings.json` holds only the service's behaviour — the log levels, the retry ladder of the bus, the token audience, the console log — and is the same everywhere. A deployment's environment comes from its environment file, `/run/secrets/environment.json`, a JSON file shaped like `appsettings.json` and read over it when it exists, in any environment; the local stack gives the same keys as environment variables. A missing or invalid value stops the start, naming the key — a deployment without its environment file stops at the first one.

| Key | What |
|---|---|
| `ConnectionStrings:Default` | The service's PostgreSQL database |
| `ConnectionStrings:redis` | Redis — the session cache |
| `RabbitMQ:Host` | The broker: a host name, or an AMQP address with its credentials |
| `Auth:Authority` | The identity provider: https, or plain http only when it is local |
| `Serilog:WriteTo:Seq:Name`, `Serilog:WriteTo:Seq:Args:serverUrl` | The Seq sink (`Seq`) and its address, an absolute http or https one — optional: without the sink the logs go to the console alone |
| `ForwardedHeaders:KnownNetworks`, `ForwardedHeaders:KnownProxies` | The edge proxies whose `X-Forwarded-*` headers are trusted — optional, none by default |
| `Diagnostics:ApiDocument` | `true` publishes the API document (`/openapi/v1.json`) and the page that reads it (`/scalar/v1`, Scalar — nothing sent outward), anonymous; off without the key |
| `Diagnostics:StackTraces` | `true` puts an exception's stack into its error answer — a developer's setting; off without the key |
| `Telemetry:Endpoint` | The OpenTelemetry receiver's base address (OTLP over HTTP — Seq's is `http://<seq>/ingest/otlp`): the service's spans and metrics go there; nothing is shipped without it |

## Endpoints

| Method | Route | Purpose |
|---|---|---|
| GET | /sessions/mine | My sessions, a feed by cursor (each with my per-player view) |
| GET | /sessions/{id} | Session details — my per-player view |
| POST | /sessions/{id}/setup | Submit my setup (games with a setup phase): `{ "setup": { … } }` — a JSON object in the game's setup contract, nothing beside it |
| POST | /sessions/{id}/turns | Make a turn: `{ "action": "EndTurn"\|"Finish"\|"Move", "payload"?: { … } }` — the payload is a JSON object in the game's move contract, nothing beside it; the history keeps the move as the game read it |
| GET | /admin/sessions | The registry of every session, by page down to 100 000 rows (admin) |
| GET | /admin/sessions/{id}/history | Turn history by cursor and status transitions (admin) |
| POST | /admin/sessions/{id}/force-finish | Force-finish (admin), with an optional verdict `{ endKind, winnerId }` |
| POST | /admin/sessions/{id}/rollback | Rollback to step (admin) |
| GET | /health | Liveness |
| GET | /ready | Readiness |
| GET | /version | Build metadata |

A read answers 200 with its body; a command (a setup, a turn, a force-finish, a rollback) answers 204. A refusal is the platform's problem (`errorCode`, `params`, `traceId`); the API document describes every route — named, under the tag `Sessions` — and names every answer, each refusal with the codes it carries.

## Build & Test

Restoring takes the platform's packages from GitHub Packages, which asks for a token even for a public package — a
classic one with `read:packages`: [how to give it](https://github.com/turn-based-game-platform/tbgp-deploy#build-a-service-from-source).
The tests start their own containers: Docker must run.

```bash
dotnet build GameService.sln
dotnet test GameService.sln
```

A service runs within the whole platform: [the platform host](https://github.com/turn-based-game-platform/tbgp-platform-host)
starts every one with its environment on .NET Aspire, and [the release](https://github.com/turn-based-game-platform/tbgp-deploy#run-it-locally)
runs them from their images.

## License

AGPLv3