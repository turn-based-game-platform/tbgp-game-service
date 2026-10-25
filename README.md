# tbgp-game-service

Turn-based game session orchestrator for the Turn-Based Game Platform. Owns the `GameSession` stateful process with a pluggable game-processor architecture.

## Stack
- .NET 10, C# 14
- ASP.NET Core Minimal APIs
- EF Core 10 + Npgsql (PostgreSQL 16+), xmin concurrency
- MassTransit 8.3 + RabbitMQ (Transactional Outbox)
- MediatR 12.4 (CQRS), FluentValidation
- Serilog + OpenTelemetry

## Architecture
- **Orchestrator** (`GameSession`) — lifecycle, turn switching, history, rollback.
- **Game processors** (`IGameProcessor`) — pluggable game rules. Two ship today: `stub` (default, EndTurn / Finish, no rules) and a real `tictactoe` (move / win / draw). The invite's `ProposedConfig.gameType` selects the game.

## Build & Run
```bash
dotnet build GameService.sln
dotnet test GameService.sln
dotnet run --project src/GameService.Api
```

## Endpoints
| Method | Route | Purpose |
|---|---|---|
| GET | /sessions/mine | My sessions |
| GET | /sessions/{id} | Session details |
| POST | /sessions/{id}/turns | Make a turn: `{ "type": "EndTurn"\|"Finish"\|"Move", "payload"?: "<game JSON>" }` |
| GET | /admin/sessions | All active sessions (admin) |
| GET | /admin/sessions/{id}/history | Turn/state history (admin) |
| POST | /admin/sessions/{id}/force-finish | Force-finish (admin) |
| POST | /admin/sessions/{id}/rollback | Rollback to step (admin) |
| GET | /health | Liveness |
| GET | /ready | Readiness |