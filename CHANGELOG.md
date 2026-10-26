# Changelog

All notable changes to the Game Service are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- **`GameOutcome` model** (`Decided`/`Draw`/`Aborted` + per-player `Standing`/`Rank`/`Score`), authored by the game processor and persisted on the session (`EndKind`/`EndReason`) and each participant (`Standing`/`Rank`/`Score`, `Score` as `numeric(18,3)`). Replaces the single nullable `WinnerId`; covers draws, several winners / points, and an undefined (aborted) result. `ForceFinish` now accepts an explicit outcome (admin award/draw), defaulting to `Aborted`. `TurnResult` carries the outcome; `InitialCreate` regenerated with the new columns.

### Changed

- Product integration events now come from the new **`TurnBasedGame.Contracts`** package (moved out of `Platform.Shared.Contracts`); bumped `Platform.Shared.*` to **1.7.0**. Behaviour unchanged; the MassTransit message urn moved to the `TurnBasedGame.Contracts.*` namespace.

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
