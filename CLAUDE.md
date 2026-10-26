# tbgp-game-service — AI Agent Instructions

## Project Type
.NET 10 microservice — Clean Architecture / DDD / CQRS. Turn-based game session orchestrator with a pluggable game-processor architecture.

## Domain Responsibility
Owns the `GameSession` stateful process (Setup → InProgress → Finished/Aborted): participant registration, processor-driven turn switching (the processor returns the next turn), turn/state history journals, rollback. The orchestrator knows **no** game rules; concrete games are pluggable processors. Two ship today: `stub` (default, EndTurn/Finish, no rules) and a real `tictactoe` (move/win/draw). A server-authoritative redesign (per-player views, explicit outcome, Setup phase, more games) is the next phase — see `architecture-docs/projects/turn-based-game-platform/game-architecture.en.md`.

## Technology Stack
- **Runtime:** .NET 10, C# 14
- **ORM:** EF Core 10.0, Npgsql (PostgreSQL 16+), xmin concurrency
- **Messaging:** MassTransit 8.3, RabbitMQ (Outbox via `MassTransit.EntityFrameworkCore`)
- **CQRS:** MediatR 12.4 (commands/queries only, NOT notifications)
- **Validation:** FluentValidation 11.11
- **Logging:** Serilog (structured, English-only messages)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (PostgreSQL)

## Pluggable Game Architecture (core concept)

- **Orchestrator** (`GameSession` aggregate) owns lifecycle, turn switching, history, rollback. It knows **nothing** about a specific game's rules.
- **Game processor** (`IGameProcessor`) is a plugin that knows one game's rules. It is a pure function: `(GameState, TurnAction, playerId) → TurnResult`.
- **`GameState`** carries `BoardState` (JSON blob) — the game-specific state (board, pieces, last move). Opaque to the orchestrator; interpreted only by the processor.
- **`TurnResult`** returns `NewBoardState` (persisted back) + `NextTurnParticipantId` + `IsFinished` + a `GameOutcome?` (set on finish). The processor **authors the outcome** (win/draw/aborted + per-player `Standing`/`Rank`/`Score`); the orchestrator only persists it and raises the finished event.
- **`GameType`** is an open string key (NOT an enum) so plugins self-register without touching the core.
- **Registration:** add `services.AddSingleton<IGameProcessor, XxxProcessor>()` in `AddGameInfrastructure()`. `GameProcessorRegistry` auto-collects all processors by `GameType`.

### Adding a new game (checklist)
1. Implement `IGameProcessor` with a unique `GameType` key.
2. Register it: `services.AddSingleton<IGameProcessor, XxxProcessor>()`.
3. Done — the orchestrator, commands and queries are untouched.

## Forbidden Patterns
- **AutoMapper** — use explicit static `FromEntity()` factory methods
- **MediatR as event bus** — `INotification` must not be used
- **Data Annotations for EF mapping** — use `IEntityTypeConfiguration<T>` exclusively
- **Custom IUnitOfWork** — `DbContext.SaveChangesAsync()` is the unit of work
- **Custom RowVersion** — use PostgreSQL `xmin` via `.UseXminAsConcurrencyToken()`
- **Magic strings** — all identifiers (error codes, game type keys) must be type-safe constants/factories
- **Direct `IPublishEndpoint` in command handlers** — events go through the platform `DomainEventDispatcherInterceptor` → Outbox. Aggregates raise `IDomainEvent`s; `GameDomainEventMapper` maps them to `IntegrationEvent`s.
- **`IQueryable<T>` from repositories** — return `Task<T?>` or `Task<List<T>>`
- **In-memory DB for tests** — use Testcontainers (real PostgreSQL container)
- **Controllers** — Minimal APIs only, `ControllerBase` forbidden
- **try/catch in endpoints** — centralized `IExceptionHandler` via `Platform.Shared.Web`

## Architectural Rules
- **Clean Architecture layers:** Domain (no ext deps except Kernel) → Application (MediatR + FluentValidation) → Infrastructure (EF Core, repos, RabbitMQ/Outbox, processor registry) → Api (Minimal APIs, thin Program.cs)
- **DDD Aggregates:** `GameSession` is the aggregate root; `SessionParticipant`, `TurnHistory`, `SessionStateHistory` are children. State changes only through explicit methods; no public setters.
- **GameSession state machine:** `Setup → InProgress → Finished`. The lifecycle `Status` is always `Finished` when a game ends; **how** it ended is the `GameOutcome.EndKind` (`Decided`/`Draw`/`Aborted`) on the session (an aborted game = `Finished` + `EndKind=Aborted`). The legacy `Status.Aborted` enum value is now unused (the outcome kind supersedes it). `force-finish` records an explicit outcome (admin award/draw), defaulting to `Aborted`.
- **Rollback:** restore state from `targetStepNumber`, mark superseded entries `IsSuperseded = true`, append `RolledBackTo` annotation. Never delete journal entries.
- **Namespaces = folder hierarchy:** `TurnBasedGame.GameService.Domain.Entities.GameSession`
- **Primary constructors** everywhere possible
- **UUIDv7 for all PKs:** `GuidV7.NewGuid()` from Kernel, never `Guid.NewGuid()`
- **Persistence via `SaveChangesBehavior`:** `SaveChangesAsync()` is called exactly once, at the end of a command, by the platform `SaveChangesBehavior`. Handlers must NOT call `SaveChangesAsync()` themselves.
- **Thin Program.cs:** config (connection string, RabbitMQ) is read inside `AddGameInfrastructure(IConfiguration)` / `AddGameMessaging(IConfiguration)`, not in Program.cs. Serilog bootstrap via `LoggingExtensions.ConfigurePlatformBootstrapLogger()` + `UsePlatformSerilog()`.

## Naming Conventions
- Solution: `GameService.sln`
- Projects: `TurnBasedGame.GameService.Domain`, `.Application`, `.Infrastructure`, `.Api`
- Tests: `TurnBasedGame.GameService.Domain.Tests`, `.Integration.Tests`
- DB tables/columns: `snake_case` (e.g., `game_sessions`, `current_turn_participant_id`)
- Endpoints: grouped in `GameEndpoints.cs` as extension methods on `IEndpointRouteBuilder`

## Endpoints
| Method | Route | Access |
|---|---|---|
| `GET` | `/sessions/mine` | Player |
| `GET` | `/sessions/{id}` | Player (participant) |
| `POST` | `/sessions/{id}/turns` | Player (participant, whose turn) |
| `GET` | `/admin/sessions` | Admin (`platform.admin`) |
| `GET` | `/admin/sessions/{id}/history` | Admin |
| `POST` | `/admin/sessions/{id}/force-finish` | Admin |
| `POST` | `/admin/sessions/{id}/rollback` | Admin |

## RabbitMQ
- **Consumes:** `chat-service.invite-accepted` → creates `GameSession` (no public create API).
- **Produces:** `game-service.game-session-started`, `game-service.game-turn-made`, `game-service.game-session-finished`.

## Build & Test Commands
```bash
dotnet build GameService.sln
dotnet test GameService.sln
dotnet format GameService.sln
```