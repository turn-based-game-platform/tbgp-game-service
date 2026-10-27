using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.Contracts.GameService;
using TurnBasedGame.GameService.Domain.Events;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Infrastructure.Messaging;

namespace TurnBasedGame.GameService.Infrastructure.Tests.Messaging;

/// <summary>
/// Verifies every game domain event maps to the correct integration event shape. This is the
/// cross-service contract: a broken mapping silently corrupts the events consumed by
/// notification-service (e.g. dropping the per-player views would break the realtime per-player push).
/// </summary>
[TestFixture]
public sealed class GameDomainEventMapperTests
{
    private readonly GameDomainEventMapper _mapper = new();

    [Test]
    public void GameSessionStarted_ShouldMapToStartedEvent()
    {
        var sessionId = Guid.CreateVersion7();
        var originId = Guid.CreateVersion7();
        var p1 = Guid.CreateVersion7();
        var p2 = Guid.CreateVersion7();

        var result = _mapper.Map(new GameSessionStartedDomainEvent(
            sessionId, "reversi", "Invite", originId, new[] { p1, p2 }, p1, Views(p1, p2)));

        result.Should().BeOfType<GameSessionStartedEvent>();
        var evt = (GameSessionStartedEvent)result!;
        evt.GameSessionId.Should().Be(sessionId);
        evt.GameType.Should().Be("reversi");
        evt.OriginType.Should().Be("Invite");
        evt.OriginId.Should().Be(originId);
        evt.ParticipantIds.Should().Equal(p1, p2);
        evt.FirstTurnParticipantId.Should().Be(p1);
        AssertOwnViews(evt.Views, p1, p2);
    }

    [Test]
    public void GameSessionRolledBack_ShouldMapToRolledBackEvent_WithViews()
    {
        var sessionId = Guid.CreateVersion7();
        var p1 = Guid.CreateVersion7();
        var p2 = Guid.CreateVersion7();

        var result = _mapper.Map(new GameSessionRolledBackDomainEvent(sessionId, "tictactoe", 2, p2, Views(p1, p2)));

        result.Should().BeOfType<GameSessionRolledBackEvent>();
        var evt = (GameSessionRolledBackEvent)result!;
        evt.GameSessionId.Should().Be(sessionId);
        evt.GameType.Should().Be("tictactoe");
        evt.StepNumber.Should().Be(2);
        evt.CurrentTurnParticipantId.Should().Be(p2);
        AssertOwnViews(evt.Views, p1, p2);
    }

    // A distinct view per player (tagged with its owner), as the aggregate produces them.
    private static ParticipantView[] Views(Guid p1, Guid p2) =>
    [
        new ParticipantView(p1, JsonSerializer.SerializeToElement(new { owner = p1 })),
        new ParticipantView(p2, JsonSerializer.SerializeToElement(new { owner = p2 }))
    ];

    // Each view is forwarded as structured JSON, untouched, to its own player.
    private static void AssertOwnViews(IReadOnlyList<GameParticipantView> views, Guid p1, Guid p2)
    {
        views.Should().HaveCount(2);
        views.Single(v => v.PlayerId == p1).View.GetProperty("owner").GetGuid().Should().Be(p1);
        views.Single(v => v.PlayerId == p2).View.GetProperty("owner").GetGuid().Should().Be(p2);
    }

    [Test]
    public void GameTurnMade_ShouldMapToTurnMadeEvent_WithGameTypeAndViews()
    {
        var sessionId = Guid.CreateVersion7();
        var mover = Guid.CreateVersion7();
        var next = Guid.CreateVersion7();
        var views = new[]
        {
            new ParticipantView(mover, JsonSerializer.SerializeToElement(new { me = 1 })),
            new ParticipantView(next, JsonSerializer.SerializeToElement(new { me = 2 }))
        };

        var result = _mapper.Map(new GameTurnMadeDomainEvent(
            sessionId, "battleship", 3, mover, "Shot", next, views));

        result.Should().BeOfType<GameTurnMadeEvent>();
        var evt = (GameTurnMadeEvent)result!;
        evt.GameSessionId.Should().Be(sessionId);
        evt.GameType.Should().Be("battleship");
        evt.StepNumber.Should().Be(3);
        evt.ActedByParticipantId.Should().Be(mover);
        evt.Action.Should().Be("Shot");
        evt.NextTurnParticipantId.Should().Be(next);
        evt.Views.Should().HaveCount(2);
        // Each view is forwarded as structured JSON, untouched, to its own player.
        evt.Views.Should().ContainSingle(v => v.PlayerId == mover).Which.View.GetProperty("me").GetInt32().Should().Be(1);
        evt.Views.Should().ContainSingle(v => v.PlayerId == next).Which.View.GetProperty("me").GetInt32().Should().Be(2);
    }

    [Test]
    public void GameSessionFinished_ShouldMapToFinishedEvent_WithOutcomeResults()
    {
        var sessionId = Guid.CreateVersion7();
        var winner = Guid.CreateVersion7();
        var loser = Guid.CreateVersion7();
        var results = new[]
        {
            new ParticipantResult(winner, ParticipantStanding.Won, Rank: 1, Score: 2.5m),
            new ParticipantResult(loser, ParticipantStanding.Lost, Rank: 2, Score: null)
        };

        var result = _mapper.Map(new GameSessionFinishedDomainEvent(
            sessionId, GameEndKind.Decided, "AllShipsSunk", results));

        result.Should().BeOfType<GameSessionFinishedEvent>();
        var evt = (GameSessionFinishedEvent)result!;
        evt.GameSessionId.Should().Be(sessionId);
        evt.FinalStatus.Should().Be("Decided");
        evt.Reason.Should().Be("AllShipsSunk");
        evt.ParticipantIds.Should().Equal(winner, loser);
        evt.Results.Should().HaveCount(2);
        var winnerResult = evt.Results.Single(r => r.PlayerId == winner);
        winnerResult.Standing.Should().Be("Won");
        winnerResult.Rank.Should().Be(1);
        winnerResult.Score.Should().Be(2.5m);
        evt.Results.Single(r => r.PlayerId == loser).Standing.Should().Be("Lost");
    }

    [Test]
    public void Map_UnknownDomainEvent_ShouldReturnNull()
    {
        _mapper.Map(new UnrelatedDomainEvent()).Should().BeNull();
    }

    private sealed record UnrelatedDomainEvent : Platform.Shared.Kernel.Domain.IDomainEvent;
}
