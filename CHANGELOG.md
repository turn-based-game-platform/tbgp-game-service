# Changelog

All notable changes to the Game Service are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
