using System.Diagnostics.CodeAnalysis;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Application.Commands.MakeTurn;
using TurnBasedGame.GameService.Application.Queries.GetSession;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Cache POLICY tests for the game-session cache, at the handler level with a fake repository and the service's own
/// cache on the test run's Redis. Verifies read-through caching, that a missing session is not cached, that
/// authorization still runs on the cached DTO (non-participant → null), and after-commit eviction (a turn drops the
/// cached session).
/// </summary>
[TestFixture]
public sealed class GameSessionCacheTests : GameWebAppTestBase
{
    private IPlatformCache Cache => Factory.Services.GetRequiredService<IPlatformCache>();

    private static GameSession NewSession(Guid inviter, Guid invitee) =>
        GameSession.CreateFromInvite(new StubGameProcessor(), Guid.CreateVersion7(), EmptyJson.Object, inviter, invitee, DateTime.UtcNow);

    [Test]
    public async Task GetSession_second_read_is_served_from_cache()
    {
        var inviter = Guid.CreateVersion7();
        var session = NewSession(inviter, Guid.CreateVersion7());
        var repo = new CountingRepository(session);
        var handler = new GetSessionQueryHandler(repo, new StubRegistry(), Cache);

        var first = await handler.Handle(new GetSessionQuery(session.Id, inviter), default);
        var second = await handler.Handle(new GetSessionQuery(session.Id, inviter), default);

        first.IsSuccess.Should().BeTrue();
        second.Value.Id.Should().Be(session.Id);
        repo.GetByIdCalls.Should().Be(1, "the second read must come from the cache");
    }

    [Test]
    public async Task A_missing_session_is_not_cached()
    {
        var session = NewSession(Guid.CreateVersion7(), Guid.CreateVersion7());
        var repo = new CountingRepository(session);
        var handler = new GetSessionQueryHandler(repo, new StubRegistry(), Cache);
        var missing = Guid.CreateVersion7();

        await handler.Handle(new GetSessionQuery(missing, Guid.CreateVersion7()), default);
        var again = await handler.Handle(new GetSessionQuery(missing, Guid.CreateVersion7()), default);

        again.Errors.Should().ContainSingle().Which.Code.Should().Be(DomainErrors.GameSession.NotFoundCode);
        repo.GetByIdCalls.Should().Be(2, "a session the database does not have is asked for again");
    }

    [Test]
    public async Task Non_participant_is_not_found_even_when_session_is_cached()
    {
        var inviter = Guid.CreateVersion7();
        var session = NewSession(inviter, Guid.CreateVersion7());
        var handler = new GetSessionQueryHandler(new CountingRepository(session), new StubRegistry(), Cache);

        await handler.Handle(new GetSessionQuery(session.Id, inviter), default);               // participant → caches
        var stranger = await handler.Handle(new GetSessionQuery(session.Id, Guid.CreateVersion7()), default);

        stranger.Errors.Should().ContainSingle().Which.Code.Should().Be(DomainErrors.GameSession.NotFoundCode,
            "a non-participant is answered as for a missing session even when the session is cached");
    }

    [Test]
    public async Task MakeTurn_evicts_the_cached_session()
    {
        var inviter = Guid.CreateVersion7();
        var session = NewSession(inviter, Guid.CreateVersion7());
        var repo = new CountingRepository(session);
        var cache = Cache;
        var collector = new CacheEvictionCollector(cache);
        var read = new GetSessionQueryHandler(repo, new StubRegistry(), cache);
        var makeTurn = new MakeTurnCommandHandler(
            repo, new StubRegistry(), collector, TimeProvider.System, NullLogger<MakeTurnCommandHandler>.Instance);

        await read.Handle(new GetSessionQuery(session.Id, inviter), default);                   // caches

        await makeTurn.Handle(new MakeTurnCommand(session.Id, inviter, TurnAction.EndTurn), default);
        await collector.FlushAsync();                                                           // behavior flushes after commit

        var before = repo.GetByIdCalls;
        await read.Handle(new GetSessionQuery(session.Id, inviter), default);
        (repo.GetByIdCalls - before).Should().Be(1, "the turn must evict the cached session so the next read reloads");
    }

    private sealed class CountingRepository(GameSession session) : IGameSessionRepository
    {
        public int GetByIdCalls { get; private set; }

        public Task<GameSession?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCalls++;
            return Task.FromResult(session.Id == id ? session : null);
        }

        public Task<GameSession?> GetByIdWithJournalAsync(Guid id, CancellationToken ct = default) => GetByIdAsync(id, ct);

        public Task<CursorPage<GameSession>> GetPageByParticipantAsync(
            Guid playerId, CursorPageRequest page, GameSessionStatus? status = null, string? gameType = null, CancellationToken ct = default)
            => Task.FromResult(new CursorPage<GameSession>([session], null, false));

        public Task<OffsetPage<GameSession>> GetRegistryPageAsync(
            OffsetPageRequest page, GameSessionStatus? status = null, string? gameType = null, CancellationToken ct = default)
            => Task.FromResult(new OffsetPage<GameSession>([session], 1));

        public Task<bool> ExistsForOriginAsync(GameSessionOriginType originType, Guid originId, CancellationToken ct = default)
            => Task.FromResult(session.OriginType == originType && session.OriginId == originId);

        public Task AddAsync(GameSession toAdd, CancellationToken ct = default) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubRegistry : IGameProcessorRegistry
    {
        public IGameProcessor Get(string gameType) => new StubGameProcessor();

        public bool TryGet(string gameType, [NotNullWhen(true)] out IGameProcessor? processor)
        {
            processor = new StubGameProcessor();
            return true;
        }
    }
}
