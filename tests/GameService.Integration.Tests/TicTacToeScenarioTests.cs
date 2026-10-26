using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Caching;
using Platform.Shared.Infrastructure;
using Platform.Shared.Kernel.Abstractions;
using TurnBasedGame.GameService.Application.Commands.MakeTurn;
using TurnBasedGame.GameService.Application.Queries.GetSession;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Plays a full Tic-Tac-Toe game to a win (X wins on the diagonal, 5 moves — not
/// exhaustive). Verifies the pluggable processor drives the session to Finished.
/// </summary>
[TestFixture]
public sealed class TicTacToeScenarioTests
{
    private ServiceProvider _provider = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = SharedTestInfrastructure.ConnectionString,
                ["ConnectionStrings:redis"] = SharedTestInfrastructure.RedisConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddGameInfrastructure(configuration);
        services.AddPlatformRedis(configuration);
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MakeTurnCommand).Assembly));
        services.AddPlatformBehaviors(withCacheInvalidation: true);

        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        await db.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }
    }

    [Test]
    public async Task PlayTicTacToe_ShouldFinishWithXWinningDiagonal()
    {
        using var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();

        var xPlayerId = Guid.CreateVersion7();
        var oPlayerId = Guid.CreateVersion7();

        var configJson = JsonSerializer.Serialize(new
        {
            boardSize = 3,
            xPlayerId,
            oPlayerId
        });

        var session = GameSession.CreateFromInvite(
            Guid.CreateVersion7(), TicTacToeProcessor.GameTypeKey, configJson, xPlayerId, oPlayerId);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();

        // X (inviter) moves first. Diagonal win: (0,0), (1,1), (2,2).
        var moves = new[]
        {
            (Player: xPlayerId, Row: 0, Col: 0), // X
            (Player: oPlayerId, Row: 0, Col: 1), // O
            (Player: xPlayerId, Row: 1, Col: 1), // X
            (Player: oPlayerId, Row: 0, Col: 2), // O
            (Player: xPlayerId, Row: 2, Col: 2), // X wins
        };

        foreach (var (player, row, col) in moves)
        {
            var payload = JsonSerializer.Serialize(new { row, col });
            var result = await mediator.Send(new MakeTurnCommand(session.Id, player, TurnAction.Move(payload)));
            result.IsSuccess.Should().BeTrue($"move ({row},{col}) by {player} should succeed");
        }

        var dto = await mediator.Send(new GetSessionQuery(session.Id, xPlayerId));
        dto.Should().NotBeNull();
        dto!.Status.Should().Be("Finished");
        dto.CurrentStepNumber.Should().Be(5);
        dto.EndKind.Should().Be("Decided", "X won on the diagonal");
        dto.Participants.Single(p => p.PlayerId == xPlayerId).Standing.Should().Be("Won");
        dto.Participants.Single(p => p.PlayerId == oPlayerId).Standing.Should().Be("Lost");

        // The board state should reflect X's winning diagonal.
        var persisted = await db.GameSessions.FirstAsync(s => s.Id == session.Id);
        persisted.BoardState.Should().Contain("\"X\"");
    }
}
