# Changelog

All notable changes to the Game Service are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- **An admin outcome must name each participant exactly once.** `GameSession.ForceFinish` with an explicit outcome (an award or a draw) rejects one that misses, repeats or adds a player — `GameSession.InvalidOutcome` (422) — instead of silently ignoring a stranger. The admin endpoint does not pass an outcome yet (it still ends a game as aborted).

### Changed

- **Explicit nulls on every channel** (`Platform.Shared.*` **1.10.0**): HTTP responses, bus messages, the session cache and the per-player views write a null property as `"field": null` instead of omitting it. Readers are unaffected.
- **Platform 1.11.0 behaviour already in effect:** errors use the new list shape `{ field, code, message, params }` (breaking for a client that parsed the old `errors` dictionary) and a request that cannot be bound is a 400 naming the field. The invite consumer retries a transient failure (the platform default ladder until this service configures `Messaging:Retry`) and consumes through the transactional inbox/outbox: `GameSessionStarted` leaves only when the new session commits (it used to reach the broker before the commit), and a redelivered `InviteAccepted` (same message id) is consumed once.

### Dependencies

- Bumped `Platform.Shared.*` to **1.10.0**, then **1.11.0**.

## [0.3.0] - 2026-10-27

### Added

- **Realtime per-player push.** Every change a player can see raises an event carrying each participant's own view (the processor's `GetPlayerView`, hidden info stripped on the server): the **start** (`GameSessionStarted` + `GameType`/`Views`), every **turn** (`GameTurnMade` + `GameType`/`Views`) and an admin **rollback** (new `GameSessionRolledBack` with `StepNumber`, `CurrentTurnParticipantId`, `Views`). Notification routes each view to its `user:{playerId}`. The server never waits for clients (no ack barrier); consistency stays on the transaction + `xmin`.
- **Enriched `GameSessionFinished`** — the full outcome: `Reason` + per-player `Results` (`Standing`/`Rank`/`Score`) alongside `FinalStatus`/`ParticipantIds`.
- **`IGameProcessor.CreateConfig(proposal, participantIds)`** — the processor builds the creation config from the initiator's proposal and the seats (Tic-Tac-Toe: inviter = X), replacing the game-specific config building that lived in the invite consumer. `GameSession.CreateFromInvite(processor, …)` now takes the game type and the setup flag from the processor, so they cannot disagree with it.
- **Mapper unit tests** (`GameService.Infrastructure.Tests`, now in the solution): every game domain event maps to the correct integration shape.

### Changed

- **Structured JSON across the processor boundary, in and out.** Config, setup, move payload, board and per-player view are `JsonElement` end to end — domain, processors, commands, HTTP and the bus; no JSON-encoded strings. HTTP: `POST /sessions/{id}/turns` takes `payload` and `POST /sessions/{id}/setup` takes `setup` as **JSON objects**; `boardState`/`configJson` (and the history's `actionPayload`) are returned as JSON objects. Text exists only at the storage edge (an EF value converter onto the `jsonb` columns).
- **One JSON policy.** The service registers `AddPlatformJson()`; the processors take the policy's `JsonSerializerOptions` by injection (the private `GameJson` options are gone) and fail fast if it is missing.
- The session cache key is versioned (`game:session:v2:{id}`), so an entry in the old shape is never read.

### Fixed

- **Admin rollback did not work in a real request.** The aggregate's turn journal is mapped apart from it and was never loaded, so a rollback in a fresh request found nothing to restore and superseded nothing (tests passed only because they reused one DbContext). The repository now loads the journal for a rollback (`GetByIdWithJournalAsync`), and a rollback without it refuses instead of corrupting the game.
- **Rollback restored neither the board nor the right player.** Each turn now journals the board it produced and the next mover, and the session keeps the board play began from (`StartBoardState`); a rollback restores both — previously the board kept the later moves and the turn went to the player who had just moved (who then moved twice).
- **A rolled-back finished game kept its outcome.** Re-opening now clears `EndKind`/`EndReason` and every participant's `Standing`/`Rank`/`Score`.
- **`GET /sessions/mine` leaked the raw board** (e.g. the opponent's whole Battleship fleet). Every player-facing read now goes through one per-player projection; admin reads stay raw by design.
- **A Tic-Tac-Toe move outside the board crashed with a 500** (`IndexOutOfRangeException`); it is now a typed `TicTacToe.OutOfBounds` (422).

### Removed

- The unused `GameConfig` record and the private `GameJson` options.

### Migration

- `InitialCreate` regenerated (pre-release policy): new `jsonb` columns `game_sessions.StartBoardState`, `turn_history.BoardStateAfter` and `turn_history.NextTurnParticipantId`; the `BoardState`/`ConfigJson` column defaults are dropped (the aggregate always sets them). Recreate local dev databases.

### Dependencies

- Bumped `TurnBasedGame.Contracts` to **1.1.0** (per-player `Views` on the started / turn-made events, the new rolled-back event, `Reason`/`Results` on the finished event).
- Bumped `Platform.Shared.*` to **1.9.0** (unified platform JSON policy: the message bus and the Redis cache now serialize with the platform defaults — camelCase, enums as strings, nulls omitted; readers still accept the previous form).

## [0.2.0] - 2026-10-27

### Added

- **`GameOutcome` model** (`Decided`/`Draw`/`Aborted` + per-player `Standing`/`Rank`/`Score`), authored by the game processor and persisted on the session (`EndKind`/`EndReason`) and each participant (`Standing`/`Rank`/`Score`, `Score` as `numeric(18,3)`). Replaces the single nullable `WinnerId`; covers draws, several winners / points, and an undefined (aborted) result. `ForceFinish` now accepts an explicit outcome (admin award/draw), defaulting to `Aborted`. `TurnResult` carries the outcome; `InitialCreate` regenerated with the new columns.
- **Per-player views + setup phase on `IGameProcessor`:** `GetPlayerView(GameState, playerId)` projects the opaque board to what a player may see (hidden info stripped on the server); `GET /sessions/{id}` now returns the caller's per-player view. `RequiresSetup` + `ApplySetup(...)` add a generic, processor-validated setup phase; sessions for such games are created in `Setup` and start only when all players' setups are valid, submitted via `POST /sessions/{id}/setup` (`SubmitSetupCommand`).
- **Battleship game** (`battleship`): hidden-state game with a setup phase — fleet placement validated server-side (bounds, straight-contiguous, no overlap, no touching even diagonally, exact fleet counts); board size 10..20 with the fleet scaling to keep ~20% density; dynamic turn (hit keeps the turn, miss passes); the view never reveals the opponent's un-hit ships. Full domain-test coverage.
- **Reversi game** (`reversi`): perfect-information game (no setup) — bracket-and-flip legality, auto-pass when a player has no move, end on board-full / both-pass with disc-majority (`MoreDiscs`) or draw (`EqualDiscs`); even board size 4..16 (default 8). Full domain-test coverage.
- **Tic-Tac-Toe** brought to full domain-test coverage (move / occupied cell / win / draw / missing config).
- **Typed per-game wire contracts:** each processor owns colocated public DTO records (`Config` / `Setup` / `Move` / `View` in `<Game>Contracts.cs`) — the single source of truth for tests and the front-end — plus the shared `CellCoord` primitive (a cell of a 2D grid). Processors (de)serialize through these under one JSON policy (camelCase, case-insensitive on read); the internal board state stays opaque and is not a contract.

### Changed

- Product integration events now come from the new **`TurnBasedGame.Contracts`** package (moved out of `Platform.Shared.Contracts`); bumped `Platform.Shared.*` to **1.7.0**. Behaviour unchanged; the MassTransit message urn moved to the `TurnBasedGame.Contracts.*` namespace.
- **Typed error contract** (`Platform.Shared.*` **1.8.0**): failures now return RFC 7807 ProblemDetails carrying a machine-readable `errorCode`, structured `params` (e.g. `{row,col}` for an occupied cell), and a `traceId` (matching the logs), with the HTTP status derived from the domain error's `DomainErrorKind` in one place; `Result` failures go through the same envelope via `ToProblem`. Processor rule violations are `422`, not-your-turn / wrong-state are `409`, a non-participant is `403`.

### Fixed

- Reversi board (de)serialization used case-sensitive JSON with mismatched key casing (stored/round-tripped state would not bind back); unified on the shared camelCase, case-insensitive policy.

## [0.1.0] - 2026-10-25

Baseline — the functionally-complete, green service at the start of continuous changelog tracking.

### Added

- **GameSession orchestrator:** `Setup → InProgress → Finished/Aborted` (`Aborted` currently unreachable). Created from an accepted invite (`InviteAccepted` consumer; no public create API), two participants, immediate start. Explicit methods only (`CreateFromInvite`, `MakeTurn`, `ForceFinish`, `RollbackTo`).
- **Pluggable game engine:** `IGameProcessor` (`ApplyTurn(GameState, TurnAction, playerId) → TurnResult`) + `GameProcessorRegistry`; open string `GameType` key so games self-register. Processor decides the next turn, finish and winner; the orchestrator knows no rules.
- **Two shipped games:** `stub` (default — EndTurn/Finish, no rules) and a real **`tictactoe`** (configurable board size, move `{row,col}`, occupied-cell/turn validation, win & full-board-draw detection). The invite's `ProposedConfig.gameType` selects the game.
- **Turn API:** `POST /sessions/{id}/turns` with `TurnAction { Type, Payload? }` (`EndTurn`/`Finish`/`Move`); validates session is InProgress and it is the caller's turn; persists `BoardState`, appends `TurnHistory`.
- **History & rollback:** append-only `TurnHistory` (ActionType + ActionPayload) and `SessionStateHistory`; admin `force-finish`, `rollback` (re-opens a finished session to the target step, marks superseded entries), and history read.
- **Messaging (RabbitMQ / Outbox):** produces `GameSessionStarted`, `GameTurnMade`, `GameSessionFinished`.
- **Platform conventions:** EF Core 10 + Npgsql, `xmin` concurrency, UUIDv7 PKs, `IAuditable`, Redis cache with after-commit eviction (`ICacheEvictionCollector`), Serilog, `/health` + `/ready`, centralized `IExceptionHandler`.
