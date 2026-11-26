using System.Data.Common;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// The journals are written from what the context tracks: neither a turn nor a rollback asks the database, row by
/// row, whether a journal entry is new.
/// </summary>
[TestFixture]
public sealed class JournalQueryTests : GameWebAppTestBase
{
    private readonly JournalExistenceQueries _queries = new();

    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.ConfigureDbContext<GameDbContext>(options => options.AddInterceptors(_queries));

    [Test]
    public async Task TurnsAndARollback_ShouldAskNoJournalRowWhetherItIsNew()
    {
        var alice = Guid.CreateVersion7();
        var bob = Guid.CreateVersion7();
        var session = await SeedSessionAsync(alice, bob);
        using var asAlice = AsPlayer(alice);
        using var asBob = AsPlayer(bob);
        using var admin = AsAdmin(Guid.CreateVersion7());
        _queries.Count = 0;

        TestLog.Act("three turns, then a rollback that loads the whole journal");
        foreach (var player in new[] { asAlice, asBob, asAlice })
        {
            (await player.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = "EndTurn" })).EnsureSuccessStatusCode();
        }

        (await admin.PostAsJsonAsync($"/admin/sessions/{session.Id}/rollback", new { targetStepNumber = 1 })).EnsureSuccessStatusCode();

        TestLog.Assert("no query asked the journal tables whether an entry exists");
        _queries.Count.Should().Be(0);
    }

    /// <summary>Counts the queries that ask a journal table whether a row exists.</summary>
    private sealed class JournalExistenceQueries : DbCommandInterceptor
    {
        public int Count;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            var text = command.CommandText;
            if (text.Contains("EXISTS", StringComparison.OrdinalIgnoreCase)
                && (text.Contains("turn_history", StringComparison.Ordinal) || text.Contains("session_state_history", StringComparison.Ordinal)))
            {
                Interlocked.Increment(ref Count);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
