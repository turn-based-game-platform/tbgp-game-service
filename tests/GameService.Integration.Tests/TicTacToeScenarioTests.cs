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
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Testing;
using Platform.Shared.Web;
using TurnBasedGame.GameService.Application.Commands.MakeTurn;
using TurnBasedGame.GameService.Application.Commands.Rollback;
using TurnBasedGame.GameService.Application.Queries.GetSession;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// A real Tic-Tac-Toe game end to end against PostgreSQL + Redis (no web, no RabbitMQ): the processor
/// is the app's own (DI, platform JSON policy), moves go in as structured JSON, the board persists as
/// jsonb and reads back — also through the Redis cache — as the typed per-player view.
/// </summary>
[TestFixture]
public sealed class TicTacToeScenarioTests
{
    private ServiceProvider _provider = null!;
    private JsonSerializerOptions _json = null!;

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
        services.AddPlatformJson();
        services.AddGameInfrastructure(configuration);
        services.AddPlatformRedisCache(configuration);
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MakeTurnCommand).Assembly));
        services.AddPlatformBehaviors();

        _provider = services.BuildServiceProvider();
        _json = _provider.GetRequiredService<JsonSerializerOptions>();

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
        TestLog.Arrange("a new Tic-Tac-Toe game; X, the inviter, moves first");
        var xPlayerId = Guid.CreateVersion7();
        var oPlayerId = Guid.CreateVersion7();
        var sessionId = await CreateGameAsync(xPlayerId, oPlayerId);

        // X (inviter) moves first. Diagonal win: (0,0), (1,1), (2,2).
        var moves = new[]
        {
            (Player: xPlayerId, Row: 0, Col: 0), // X
            (Player: oPlayerId, Row: 0, Col: 1), // O
            (Player: xPlayerId, Row: 1, Col: 1), // X
            (Player: oPlayerId, Row: 0, Col: 2), // O
            (Player: xPlayerId, Row: 2, Col: 2), // X wins
        };

        TestLog.Act("X and O play the five moves; X completes the diagonal");
        foreach (var (player, row, col) in moves)
        {
            var result = await SendInNewScope(new MakeTurnCommand(sessionId, player, Move(row, col)));
            result.IsSuccess.Should().BeTrue($"move ({row},{col}) by {player} should succeed");
        }

        using var scope = _provider.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var dto = (await mediator.Send(new GetSessionQuery(sessionId, xPlayerId))).Value;
        TestLog.Assert("the game is Decided — X won, O lost — and the board shows the diagonal");
        dto.Should().NotBeNull();
        dto!.Status.Should().Be(GameSessionStatus.Finished);
        dto.CurrentStepNumber.Should().Be(5);
        dto.EndKind.Should().Be(GameEndKind.Decided, "X won on the diagonal");
        dto.Participants.Single(p => p.PlayerId == xPlayerId).Standing.Should().Be(ParticipantStanding.Won);
        dto.Participants.Single(p => p.PlayerId == oPlayerId).Standing.Should().Be(ParticipantStanding.Lost);

        // The board persisted as jsonb holds X's winning diagonal (row-major cells 0, 4, 8).
        var view = dto.BoardState.Deserialize<TicTacToeView>(_json)!;
        new[] { view.Cells[0], view.Cells[4], view.Cells[8] }.Should().OnlyContain(c => c == "X");
    }

    [Test]
    public async Task GetSession_servedFromTheRedisCache_stillReturnsTheTypedView()
    {
        var xPlayerId = Guid.CreateVersion7();
        var oPlayerId = Guid.CreateVersion7();
        var sessionId = await CreateGameAsync(xPlayerId, oPlayerId);
        await SendInNewScope(new MakeTurnCommand(sessionId, xPlayerId, Move(1, 1)));

        // First read caches the session in Redis; the second is served from it (a JSON round trip).
        using var scope = _provider.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        await mediator.Send(new GetSessionQuery(sessionId, oPlayerId));
        var cached = (await mediator.Send(new GetSessionQuery(sessionId, oPlayerId))).Value;

        cached!.BoardState.ValueKind.Should().Be(JsonValueKind.Object, "the board is structured JSON, not a JSON-encoded string");
        cached.BoardState.Deserialize<TicTacToeView>(_json)!.Cells[4].Should().Be("X");
        cached.ConfigJson.Deserialize<TicTacToeConfig>(_json)!.XPlayerId.Should().Be(xPlayerId);
    }

    [Test]
    public async Task Rollback_ShouldRestoreTheRealBoard_AndTheTurn()
    {
        var xPlayerId = Guid.CreateVersion7();
        var oPlayerId = Guid.CreateVersion7();
        var sessionId = await CreateGameAsync(xPlayerId, oPlayerId);
        await SendInNewScope(new MakeTurnCommand(sessionId, xPlayerId, Move(0, 0))); // step 1: X
        await SendInNewScope(new MakeTurnCommand(sessionId, oPlayerId, Move(1, 1))); // step 2: O
        await SendInNewScope(new MakeTurnCommand(sessionId, xPlayerId, Move(2, 2))); // step 3: X

        var rollback = await SendInNewScope(new RollbackCommand(sessionId, 1));
        rollback.IsSuccess.Should().BeTrue();

        using var scope = _provider.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var dto = (await mediator.Send(new GetSessionQuery(sessionId, xPlayerId))).Value;
        dto!.CurrentStepNumber.Should().Be(1);
        dto.CurrentTurnParticipantId.Should().Be(oPlayerId, "after X's first move it is O's turn");
        var cells = dto.BoardState.Deserialize<TicTacToeView>(_json)!.Cells;
        cells[0].Should().Be("X", "X's first move stands");
        cells.Count(c => c != null).Should().Be(1, "the later moves are rolled back off the board");

        // And play continues correctly from there: O may move into a cell that was taken before the rollback.
        var replay = await SendInNewScope(new MakeTurnCommand(sessionId, oPlayerId, Move(2, 2)));
        replay.IsSuccess.Should().BeTrue();
    }

    private TurnAction Move(int row, int col) => TurnAction.Move(JsonSerializer.SerializeToElement(new TicTacToeMove(row, col), _json));

    private async Task<Guid> CreateGameAsync(Guid xPlayerId, Guid oPlayerId)
    {
        using var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var processor = scope.ServiceProvider.GetRequiredService<IGameProcessorRegistry>().Get(TicTacToeProcessor.GameTypeKey);

        var session = GameSession.CreateFromInvite(
            processor, Guid.CreateVersion7(), JsonSerializer.SerializeToElement(new TicTacToeProposal(3), _json), xPlayerId, oPlayerId,
            DateTime.UtcNow);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();
        return session.Id;
    }

    private async Task<Result> SendInNewScope(IRequest<Result> command)
    {
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().Send(command);
    }
}
