using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Infrastructure.Tests.Data;

/// <summary>
/// The service's own tables have no shadow property but the concurrency token: a shadow property is a column no code
/// sets, and it usually comes from a relationship named by a string that matches no member. Read from the model the
/// migrations are generated from; no database needed. MassTransit's tables are its own business.
/// </summary>
[TestFixture]
public sealed class SchemaTests
{
    private const string ConcurrencyToken = "xmin";

    [Test]
    public void TheServicesTables_ShouldHaveNoShadowProperty_ButTheConcurrencyToken()
    {
        using var context = new GameDbContextFactory().CreateDbContext([]);

        var shadows = context.Model.GetEntityTypes()
            .Where(entity => entity.ClrType.Assembly == typeof(GameSession).Assembly)
            .SelectMany(entity => entity.GetProperties()
                .Where(property => property.IsShadowProperty() && property.Name != ConcurrencyToken)
                .Select(property => $"{entity.DisplayName()}.{property.Name}"));

        shadows.Should().BeEmpty();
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
