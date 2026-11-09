using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Infrastructure.Tests.Data;

[TestFixture]
public sealed class SchemaTests
{
    [Test]
    public void TheServicesTables_ShouldHaveNoShadowProperty_ButTheConcurrencyToken()
    {
        using var context = new GameDbContextFactory().CreateDbContext([]);

        SchemaChecks.ShadowProperties(context.Model, typeof(GameSession).Assembly).Should().BeEmpty();
    }

    [Test]
    public void TheParticipantsTable_ShouldHaveExactlyTheColumnsOfItsProperties()
    {
        using var context = new GameDbContextFactory().CreateDbContext([]);
        var participant = context.Model.FindEntityType(typeof(GameSessionPlayer))!;
        var table = StoreObjectIdentifier.Table(participant.GetTableName()!);

        participant.GetProperties().Select(property => property.GetColumnName(table)).Should().BeEquivalentTo(
            "id", "game_session_id", "player_id", "turn_order", "standing", "rank", "score");
    }
}
