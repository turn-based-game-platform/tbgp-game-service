# tbgp-game-service — AI Agent Instructions

## Project Type
.NET 10 microservice — Clean Architecture / DDD / CQRS. Turn-based game session orchestrator with a pluggable game-processor architecture.

## Domain Responsibility
Owns the `GameSession` stateful process (Setup → InProgress → Finished): participant registration, processor-driven turn switching (the processor returns the next turn), turn/state history journals, rollback. The orchestrator knows **no** game rules; concrete games are pluggable processors. Four ship today: `stub` (default, EndTurn/Finish only, no rules), `tictactoe` (move/win/draw), `battleship` (hidden state + setup phase, dynamic turn) and `reversi` (bracket-and-flip, auto-pass, disc majority). The server-authoritative redesign — per-player views (`GetPlayerView`), explicit `GameOutcome`, a generic Setup phase, typed per-game wire contracts crossing the processor boundary as structured JSON (`JsonElement`) both ways, and the realtime per-player push (start / turn / rollback via Notification) — **has shipped**. Processors take the platform JSON policy (`JsonSerializerOptions` from `AddPlatformJson`) by injection — never ad-hoc options; text exists only at the `jsonb` edge (EF converter) and where the invite's proposal arrives as text on the bus (the consumer parses it once). A rollback loads the turn journal (`GetByIdWithJournalAsync`) and restores the board + next mover recorded there. Next: the game catalog and the in-chat lobby.

## Technology Stack
- **Runtime:** .NET 10, C# 14
- **ORM:** EF Core 10.0, Npgsql (PostgreSQL 18; 17 at least — the built-in `C.UTF-8` collation), xmin concurrency
- **Messaging:** MassTransit 8.3, RabbitMQ (Outbox via `MassTransit.EntityFrameworkCore`)
- **CQRS:** MediatR 12.4.1 (commands/queries only, NOT notifications)
- **Validation:** FluentValidation 12.2
- **Logging:** Serilog (structured, English-only messages)
- **Testing:** NUnit 4, FluentAssertions 7, Testcontainers (PostgreSQL, Redis — the platform's `ServiceTestContainers`), `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogger`, for the business lines), `Microsoft.Extensions.TimeProvider.Testing` (`FakeTimeProvider`), MassTransit's test harness

## Pluggable Game Architecture (core concept)

- **Orchestrator** (`GameSession` aggregate) owns lifecycle, turn switching, history, rollback. It knows **nothing** about a specific game's rules.
- **Game processor** (`IGameProcessor`) is a plugin that knows one game's rules. Pure functions, structured JSON (`JsonElement`) in and out: `CreateConfig(proposal, participantIds) → config`, `ApplyTurn(GameState, TurnAction, playerId) → TurnResult`, `ApplySetup(GameState, setup, playerId) → SetupResult` (only when `RequiresSetup`), `GetPlayerView(GameState, targetPlayerId) → JsonElement`. Processors take the injected platform `JsonSerializerOptions` (the policy is required — resolving one fails fast without `AddPlatformJson`).
- **`GameState`** carries `BoardState` (JSON blob) — the game-specific state (board, pieces, last move). Opaque to the orchestrator; interpreted only by the processor.
- **Wire contracts (per processor):** each game owns public DTO records (`Config`/`Setup`/`Move`/`View` in `<Game>Contracts.cs`; the stub has none — only its codes and how it ends) and the constants of its codes and end reasons (`<Game>Errors`, `<Game>EndReasons`; the shared `Finished` in `GameEndReasons`) — the single source of truth for tests and the front-end `GameRenderer` (its one-to-one mirror). A processor refuses through `GameRefusal`: what its rules refuse (a move, a setup, an option) is `Illegal` (422), what its state cannot take now is `Conflict` (409); the orchestrator answers with that kind as it is. Processors (de)serialize through them with the injected platform JSON policy (camelCase, case-insensitive reads, nulls written explicitly, enums by name). Shared primitive: `CellCoord(Row, Col)` (a 2D grid cell). The internal `BoardState` is **not** a contract and may differ from the view (hidden info). `GetPlayerView` is the anti-cheat boundary — the client only ever gets the view. A `Setup` and a `Move` are read whole or refused: a field beyond the record or a coordinate left out (it would read as zero) is the game's `InvalidSetup` / `InvalidMove` (422) — the records carry `[JsonUnmappedMemberHandling(Disallow)]` and `[JsonRequired]` (`CellCoord` too). A game without moves refuses a `Move` (`stub` — `Stub.InvalidAction`).
- **`TurnResult`** returns `NewBoardState` (persisted back) + `NextTurnParticipantId` + `IsFinished` + `Move` (the move as the processor read it, written anew in its contract — what the turn journal keeps, never the client's payload; null for EndTurn / Finish) + a `GameOutcome?` (set on finish). The processor **authors the outcome** (win/draw/aborted + per-player `Standing`/`Rank`/`Score`); the orchestrator only persists it and raises the finished event.
- **`GameType`** is an open string key (NOT an enum) so plugins self-register without touching the core.
- **Registration:** add `services.AddSingleton<IGameProcessor, XxxProcessor>()` in `AddGameInfrastructure()`. `GameProcessorRegistry` auto-collects all processors by `GameType`.

### Adding a new game (checklist)
1. Define its wire contract in `<Game>Contracts.cs` (`Config`/`Setup`/`Move`/`View` records; reuse `CellCoord` for 2D-grid games; its `<Game>Errors` and `<Game>EndReasons` constants).
2. Implement `IGameProcessor` with a unique `GameType` key, (de)serializing through those records; `CreateConfig` checks the options now (an option the game cannot be played with is refused, never replaced by a default), and every refusal goes through `GameRefusal` with its kind.
3. Register it: `services.AddSingleton<IGameProcessor, XxxProcessor>()`.
4. Done — the orchestrator, commands and queries are untouched.

## Forbidden Patterns
- **AutoMapper** — use explicit static `FromEntity()` factory methods
- **MediatR as event bus** — `INotification` must not be used
- **Data Annotations for EF mapping** — use `IEntityTypeConfiguration<T>` exclusively
- **Custom IUnitOfWork** — `DbContext.SaveChangesAsync()` is the unit of work
- **Custom RowVersion** — PostgreSQL's `xmin`, which the platform maps on every aggregate root itself (`PlatformMapping`, with the bound of the audit columns); no configuration repeats it
- **Magic strings** — all identifiers (error codes, game type keys) must be type-safe constants/factories
- **Direct `IPublishEndpoint` in command handlers** — events go through the platform `DomainEventDispatcherInterceptor` → Outbox. Aggregates raise `IDomainEvent`s; `GameDomainEventMapper` maps them to `IntegrationEvent`s.
- **`IQueryable<T>` from repositories** — return `Task<T?>` or `Task<List<T>>`
- **In-memory DB for tests** — use Testcontainers (real PostgreSQL container)
- **Controllers** — Minimal APIs only, `ControllerBase` forbidden
- **try/catch in endpoints** — centralized `IExceptionHandler` via `Platform.Shared.Web`

## Architectural Rules
- **Clean Architecture layers:** Domain (no ext deps except Kernel) → Application (MediatR + FluentValidation) → Infrastructure (EF Core, repos, RabbitMQ/Outbox, processor registry) → Api (Minimal APIs, thin Program.cs)
- **DDD Aggregates:** `GameSession` is the aggregate root; `SessionParticipant`, `TurnHistory`, `SessionStateHistory` are children. State changes only through explicit methods; no public setters. The journals are mapped apart from the session, yet the database holds each entry to its session (foreign keys, `RESTRICT`: a session is never deleted) — `ForeignKeyTests` hold it.
- **GameSession state machine:** `Setup → InProgress → Finished`. The lifecycle `Status` is always `Finished` when a game ends; **how** it ended is the `GameOutcome.EndKind` (`Decided`/`Draw`/`Aborted`) on the session (an aborted game = `Finished` + `EndKind=Aborted`). The domain's `ForceFinish` accepts an explicit outcome (admin award/draw), defaulting to `Aborted`; the HTTP `force-finish` endpoint passes the admin's verdict (an optional body `{ endKind, winnerId }`).
- **Rollback:** restore state from `targetStepNumber`, mark superseded entries `IsSuperseded = true`, append `RolledBackTo` annotation. Never delete journal entries.
- **Namespaces = folder hierarchy:** `TurnBasedGame.GameService.Domain.Entities.GameSession`
- **Primary constructors** everywhere possible
- **UUIDv7 for all PKs:** `GuidV7.NewGuid()` from Kernel, never `Guid.NewGuid()`
- **Persistence via `SaveChangesBehavior`:** `SaveChangesAsync()` is called exactly once, at the end of a command, by the platform `SaveChangesBehavior`. Handlers must NOT call `SaveChangesAsync()` themselves.
- **Thin Program.cs:** config (connection string, RabbitMQ) is read inside `AddGameInfrastructure(IConfiguration)` / `AddGameMessaging(IConfiguration)`, not in Program.cs. Serilog bootstrap via `LoggingExtensions.ConfigurePlatformBootstrapLogger()` + `UsePlatformSerilog()`.
- **Exception / error contract:** centralized `IExceptionHandler` (`Platform.Shared.Web`) maps `ValidationException`→400 and `DomainException`→HTTP status by its `DomainErrorKind` (`NotFound`→404, `Forbidden`→403, `Unauthorized`→401, `Validation`→422, `Conflict`→409), a unique-index violation→409, a transient infrastructure failure (database, Redis, timeout)→503 + `Retry-After`, other→500 — all as RFC 7807 ProblemDetails with `errorCode`/`traceId`/`params`. Endpoints returning a `Result` answer through `result.ToResponse(http)` — a success with a value 200 and its body, one without (a command) 204, a failure the same envelope — the reads too: a query that can find nothing returns a `Result` (the lists return their page). Every endpoint's answer is typed (`Results<Ok<T>, ProblemHttpResult>`, `Results<NoContent, ProblemHttpResult>`, `Ok<T>`), never an anonymous object, and every route declares the refusals its handler, domain or game may answer (`ProducesProblem`: 404; a command also 409 and 422) — the platform adds its own (400, 401, 403, 413, 415, 429, 503). `ApiDocumentTests` holds the document whole (`ApiDocumentChecks`), each route's refusals, and a request body's bounds (`[Range]` on `RollbackRequest`, from `GameSession.StartStepNumber` — the document's, for a client; the validator holds the rule).
- **The API document:** `/openapi/v1.json` and the page that reads it (`MapPlatformOpenApi`, anonymous) are published only where the deployment sets `Diagnostics:ApiDocument`; `Diagnostics:StackTraces` puts an exception's stack into its error answer — both the deployment's environment, off without them, whatever the environment's name. A processor's refusal surfaces through the `GameSession` bridge with the kind the processor gave (its rules — 422, its state — 409); not-your-turn / wrong-lifecycle-state are `Conflict` (409). `UsePlatformWeb()` runs first in the pipeline, right after `UsePlatformRequestLogging()`, so a failure anywhere below it answers the same way.
- **Not found is one answer:** a session that is missing and one that is not the caller's answer the same 404 `GameSession.NotFound` (`DomainErrors.GameSession.NotFoundCode`), on reads and commands alike — a 403 would tell a stranger that the game exists; an admin asking the history of a missing session gets it too. `SessionNotFoundTests` holds it.
- **Access:** every route requires a signed-in caller unless it declares `.AllowAnonymous()` (the platform's fallback policy) — only the probes do, and the API document where it is published; every `/admin` route requires `PlatformPolicies.Admin`. `RouteAccessTests` holds both. A route reads its caller with `IUserContext.RequireUserId()` (a token naming no account is a 401).
- **Time:** the domain never reads the clock — a method that needs "now" takes it (`DateTime nowUtc`; `createdAtUtc` / `occurredAtUtc` where it names a moment), and the handlers and the consumer pass the registered `TimeProvider`'s; the platform's interceptors stamp the audit fields from the same clock. The tests fix it with `FakeTimeProvider` (`SessionClockTests`).
- **The shared checks:** `Platform.Shared.Build` is a global package reference — analyzers as errors, the banned APIs (no `DateTime.UtcNow`, no `Guid.NewGuid` in code), the layers' references (the application layer reaches no database, bus or cache package: `PSB0002`).
- **Lists (`GameLists`, `GameListQueries`):** "my games" is a cursor feed by session id (a UUIDv7 — the order they were created), newest first, filtered by `status` and `gameType`, served by `ix_game_session_players_player_sessions` on (`player_id`, `game_session_id`), which is unique — a player has one seat in a session. Its cursor runs on the seat, so a page reads only the player's own rows at any depth, and the sessions are then loaded by id. The admin registry is read by page: every session, `status` and `gameType`, `sort` by `id` or `finishedAt` (`ix_game_sessions_status`, `ix_game_sessions_game_type`, `ix_game_sessions_finished`), down to 100 000 rows (`page × pageSize`; a deeper page is a 400 `Validation.PageTooDeep` under `page` — the libraries' `OffsetPageRules`). A session's history: its turns are a cursor feed by step number (`ix_turn_history_feed`; a rollback repeats a step, the id closes the order), its status transitions a list of at most 100, the newest first. An enum in a query or a body is spelled as the responses spell it: the platform refuses anything else, so no validator repeats it (a query's enum is declared `EnumName<T>`; a plain enum would also take a number).
- **Index names:** an index named in the model gets its database name only through `HasDatabaseName`; the list tests check the index by that name, on a table holding a realistic volume and distribution, vacuumed and analyzed (for a common status or game the planner rightly walks the primary key back and filters instead).
- **The database:** UTF-8, the built-in `C.UTF-8` collation (platform libs check it before the migrations; another database stops the start). Tests start their containers with `ServiceTestContainers` — the local stack's versions.
- **Settings:** `appsettings.json` holds only the service's behaviour (log levels, the retry ladder, the token audience, the console log), and `SettingsTests` keeps it so. The deployment's environment — `ConnectionStrings:Default`, `ConnectionStrings:redis`, `RabbitMQ:Host`, `Auth:Authority`, the Seq sink, what a developer is shown (`Diagnostics:ApiDocument`, `Diagnostics:StackTraces`) — comes from the environment file (`UsePlatformEnvironmentFile`, the first call after the builder: `/run/secrets/environment.json`, read when it exists, in any environment — a deployment without it stops at the first key it misses, `EnvironmentFileTests`); the local stack gives the same keys as environment variables. The platform libs check them at start — a missing or invalid value stops the start with the key's name, no `localhost` fallback in code; `Auth:Authority` is https, or plain http only when it is local; a Seq sink the configuration names needs an absolute http or https address, and without it the logs go to the console alone. The test host (`UsePlatformTestHost`) sets them itself: the run's database and Redis, the unreachable test broker, a local identity provider address nothing calls.
- **Redis — only a cache:** a session is cached read-through (`GetOrSetAsync`, key `game:session:{id}`; a missing session is not cached, nor one a turn replaced while it was read — the platform's read-through, libs 1.30.0 — and no shape version is raised by hand: the entry carries its type's shape) and evicted after the commit, best effort (`AddPlatformRedisCache`): with Redis down a read goes to the database. The participant check runs on the cached DTO, so a stranger never reads a cached session. The cache policy is tested on the test run's Redis, never on a double.
- **Request bodies:** at most 64 KB on any route (the platform's default, `RequestLimits`); no route of this service declares more — a move or a setup is a few hundred bytes.
- **Health checks:** `/health` (liveness, no deps) + `/ready` (readiness from the platform registrations: PostgreSQL — hard; Redis, the bus and the outbox — `degraded`, the service stays ready). The image's `HEALTHCHECK` runs the service itself with `--healthcheck` (exec form — the chiseled image has no shell): `Program.cs`'s first statement, `ReadinessProbe.RunIfAskedAsync`, asks the running process's `/ready` on the loopback and exits 0 or 1 without starting — so Docker knows the service is ready, not only started.
- **Serilog:** levels only from `Logging:LogLevel` (Serilog writes, it does not filter).
- **Explicit logs:** source-generated methods (`[LoggerMessage]`) in `Application/Logging/GameLog.cs` — a game started, ended (with how), force-finished, rolled back, an invite's proposal refused (with its code). A line names the session (or the invite) by id; who acted is the request's `UserId`, added to every line by the platform's enricher (so a target parameter is never named `UserId`). No line carries a board or a move.

## Naming Conventions
- Solution: `GameService.sln`
- Projects: `TurnBasedGame.GameService.Domain`, `.Application`, `.Infrastructure`, `.Api`
- Tests: `TurnBasedGame.GameService.Domain.Tests`, `.Infrastructure.Tests`, `.Integration.Tests`
- DB tables/columns: `snake_case` (e.g., `game_sessions`, `current_turn_participant_id`)
- Endpoints: grouped in `GameEndpoints.cs` as extension methods on `IEndpointRouteBuilder`

## Endpoints
| Method | Route | Access |
|---|---|---|
| `GET` | `/sessions/mine?limit=&before=&after=&sort=&status=&gameType=` | Player (a cursor feed, newest first, each game in the caller's own view) |
| `GET` | `/sessions/{id}` | Player (participant) — returns the caller's per-player view |
| `POST` | `/sessions/{id}/setup` | Player (participant) — submit setup (games with `RequiresSetup`) |
| `POST` | `/sessions/{id}/turns` | Player (participant, whose turn) |
| `GET` | `/admin/sessions?page=&pageSize=&sort=&status=&gameType=` | Admin (`platform.admin`; the registry of every session, the raw state) |
| `GET` | `/admin/sessions/{id}/history?limit=&before=&after=&sort=` | Admin (`turns` — a cursor feed by step; `states` — at most 100; a missing session — 404) |
| `POST` | `/admin/sessions/{id}/force-finish` | Admin |
| `POST` | `/admin/sessions/{id}/rollback` | Admin |
| `GET` | `/health` | Public |
| `GET` | `/ready` | Public |
| `GET` | `/version` | Public |

## RabbitMQ
- **Consumes:** `chat-service.invite-accepted` → creates `GameSession` (no public create API). The consumer lives in the infrastructure (`Infrastructure/Messaging/InviteAcceptedConsumer.cs`) and saves its own context — no pipeline saves for a consumer. One session per invite: the consumer skips an invite that has one, and a unique index on (`origin_type`, `origin_id`) refuses the second insert of a race. A proposal no game can be created from — not a JSON object, a `gameType` that is not a string (`Proposal.Malformed`), an unknown game (`Proposal.UnknownGame`), options the game refuses (its `InvalidConfig`, `PlayerCount`), an inviter who is the invitee (`Proposal.PlayerSeatedTwice`, refused by the domain — a player has one seat in a session) — creates none: it is logged (`GameLog.ProposalRefused`, a Warning) and consumed, never retried and never swapped for the stub or a default. It retries on the ladder of `Messaging:Retry` (1 s, 5 s, 15 s) and runs through the transactional inbox and outbox, so `GameSessionStarted` leaves only when the session commits.
- **Produces:** `game-service.game-session-started`, `game-service.game-turn-made`, `game-service.game-session-finished`, `game-service.game-session-rolled-back` (start / turn / rollback carry each participant's own view).

## Commits & versioning
- `type(scope): description`, single line, no body, no co-author. Scope = the area in this repo: `domain`, `application`, `infrastructure`, `api`, `messaging`, `caching`, a game key (`tictactoe`, `battleship`, `reversi`), `docker`, `workflows`, `deps`, `release`; a document — `readme`, `claude`, `changelog`.
- **The pull request's checks** (`.github/workflows/pr-pipeline.yml`, on a pull request to `develop` or `main`): restore, gitleaks over the pull request's commits (the platform's text rules from the shared checks' package, extending `.gitleaks.toml`; the image pinned by digest), build, the format gate (whitespace, style, analyzers), the tests. The SDK is the one `global.json` names, in CI and in the image too.
- Own SemVer in `<VersionPrefix>` (`Directory.Build.props`) + `CHANGELOG.md`. Every merge to `main` releases the service: `.github/workflows/main-pipeline.yml` runs the gate again, builds the image from the `Dockerfile` (two stages; the package-feed token is a BuildKit secret), pushes it to GHCR (tags: the version and `sha-<commit>`) and tags the merge commit `vX.Y.Z` (annotated, naming the image digest), then publishes the version's release page on GitHub (its `CHANGELOG.md` section, the image by digest, the changes since the version before); a version already tagged, or without a changelog section, stops it before anything is published — so every merge to `main` carries a new version, a dependency-only change included. Merges to `develop` are not tagged; changes gather under `## [Unreleased]`.

## Build & Test Commands
```bash
dotnet build GameService.sln
dotnet test GameService.sln
dotnet format GameService.sln
```