using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>What a session is saved as and read back from a fresh scope, where nothing is left tracked to hide a gap.</summary>
[TestFixture]
public sealed class GameSessionPersistenceTests : GameWebAppTestBase
{
    [Test]
    public async Task Participants_ShouldLoadWithTheirSession_InTheirSeats()
    {
        var inviter = Guid.CreateVersion7();
        var invitee = Guid.CreateVersion7();
        var seeded = await SeedSessionAsync(inviter, invitee);

        using var scope = Factory.Services.CreateScope();
        var session = await scope.ServiceProvider.GetRequiredService<IGameSessionRepository>().GetByIdAsync(seeded.Id);

        session!.Participants.OrderBy(p => p.TurnOrder).Select(p => p.PlayerId).Should().Equal(inviter, invitee);
        session.Participants.Should().OnlyContain(p => p.GameSessionId == seeded.Id);
    }
}
