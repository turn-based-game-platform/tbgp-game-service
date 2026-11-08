using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Infrastructure.Data;
using TurnBasedGame.GameService.Infrastructure.Data.Configurations;
using TurnBasedGame.GameService.Infrastructure.Repositories;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>The game's lists, read by cursor or by page and filtered, and the indexes that serve them, by name.</summary>
[TestFixture]
public sealed class GameListTests : GameWebAppTestBase
{
    private const string MySessions = "/sessions/mine";

    [Test]
    public async Task MySessions_ShouldWalkEverySessionOnce_NewestFirst_WhileGamesStart()
    {
        TestLog.Arrange("Alice with seven games, and a game she has no seat in");
        var alice = Guid.CreateVersion7();
        var seeded = new List<Guid>();
        for (var i = 0; i < 7; i++)
        {
            seeded.Add((await SeedSessionAsync(alice, Guid.CreateVersion7())).Id);
        }

        var foreign = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        TestLog.Act("scroll back three at a time, a new game starting after each page");
        using var client = AsPlayer(alice);
        var walked = await ListChecks.WalkAsync(
            cursor => PageAsync<SessionRow>(client, $"{MySessions}?limit=3" + Before(cursor)),
            session => session.Id,
            betweenPages: () => SeedSessionAsync(alice, Guid.CreateVersion7()));

        TestLog.Assert("every game that existed is read once, newest first, and none of anyone else's");
        walked.Select(s => s.Id).Should().Contain(seeded).And.NotContain(foreign.Id);
        walked.Select(s => s.Id).Should().BeInDescendingOrder();
    }

    [Test]
    public async Task MySessions_ShouldFilterByStatusAndGame_InTheNamesOfTheResponses()
    {
        TestLog.Arrange("Alice: a stub game finished, a stub game in play, Tic-Tac-Toe in play, Battleship in setup");
        var alice = Guid.CreateVersion7();
        var finished = await SeedSessionAsync(alice, Guid.CreateVersion7());
        var playing = await SeedSessionAsync(alice, Guid.CreateVersion7());
        var ticTacToe = await SeedSessionAsync(TicTacToeProcessor.GameTypeKey, J(new TicTacToeProposal(3)), alice, Guid.CreateVersion7());
        var inSetup = await SeedSessionAsync(BattleshipProcessor.GameTypeKey, J(new BattleshipConfig(10)), alice, Guid.CreateVersion7());
        using var client = AsPlayer(alice);
        (await client.PostAsJsonAsync($"/sessions/{finished.Id}/turns", new { action = "Finish" })).EnsureSuccessStatusCode();

        TestLog.Act("Alice narrows the list by each status, by a game, and by both");
        var ofStatus = new Dictionary<GameSessionStatus, IEnumerable<Guid>>();
        foreach (var status in new[] { GameSessionStatus.Setup, GameSessionStatus.InProgress, GameSessionStatus.Finished })
        {
            ofStatus[status] = await IdsAsync(client, $"{MySessions}?status={status}");
        }

        var ofGame = await IdsAsync(client, $"{MySessions}?gameType={StubGameProcessor.GameTypeKey}");
        var ofBoth = await IdsAsync(client, $"{MySessions}?gameType={StubGameProcessor.GameTypeKey}&status={GameSessionStatus.InProgress}");

        TestLog.Assert("each filter leaves exactly its games");
        ofStatus[GameSessionStatus.Setup].Should().BeEquivalentTo([inSetup.Id]);
        ofStatus[GameSessionStatus.InProgress].Should().BeEquivalentTo([playing.Id, ticTacToe.Id]);
        ofStatus[GameSessionStatus.Finished].Should().BeEquivalentTo([finished.Id]);
        ofGame.Should().BeEquivalentTo([finished.Id, playing.Id]);
        ofBoth.Should().BeEquivalentTo([playing.Id]);
    }

    [Test]
    public async Task MySessions_ShouldRefuseABadLimitSortCursorOrStatus_UnderItsField()
    {
        using var client = AsPlayer(Guid.CreateVersion7());

        (await ErrorAsync(client, $"{MySessions}?limit=0")).Field.Should().Be("limit");
        (await ErrorAsync(client, $"{MySessions}?limit=101")).Field.Should().Be("limit");
        (await ErrorAsync(client, $"{MySessions}?sort=createdAt")).Should().Be(("sort", ListErrorCodes.SortNotAllowed));
        (await ErrorAsync(client, $"{MySessions}?status=9")).Field.Should().Be("status");

        // A cursor of another order is not this feed's: it is refused under the parameter it was sent in.
        var foreign = new PageCursor("name,id", [JsonSerializer.SerializeToElement("a")], Guid.CreateVersion7()).Encode();
        (await ErrorAsync(client, $"{MySessions}?after={Uri.EscapeDataString(foreign)}"))
            .Should().Be(("after", ListErrorCodes.InvalidCursor));
    }

    [TestCase("inprogress")]
    [TestCase("Bogus")]
    public async Task MySessions_ShouldRefuseAStatusNotSpelledAsTheResponsesSpellIt(string status)
    {
        using var client = AsPlayer(Guid.CreateVersion7());

        var response = await client.GetAsync($"{MySessions}?status={status}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be("General.BadRequest");
    }

    [Test]
    public async Task MySessions_ShouldBeServedByThePlayersIndex()
    {
        // Which index the planner takes depends on the statistics, so the tables hold what live ones would — many players,
        // a few games each — vacuumed and analyzed as autovacuum keeps them.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var players = Enumerable.Range(0, 200).Select(_ => Guid.CreateVersion7()).ToList();
        var processor = new StubGameProcessor();
        for (var i = 0; i < 1200; i++)
        {
            db.GameSessions.Add(GameSession.CreateFromInvite(
                processor, Guid.CreateVersion7(), EmptyJson.Object, players[i % players.Count], players[(i + 1) % players.Count]));
        }

        await db.SaveChangesAsync();
        await AnalyzeAsync(db, typeof(GameSession), typeof(GameSessionPlayer));

        foreach (var sort in new[] { "-id", "id" })
        {
            var first = await GameListQueries.MySessionsFeed(db, players[0], null, null)
                .ToCursorPageAsync(GameListQueries.MySessions, new CursorPageRequest(5, Sort: sort));
            var cursor = sort.StartsWith('-') ? new CursorPageRequest(5, Before: first.NextCursor, Sort: sort)
                : new CursorPageRequest(5, After: first.NextCursor, Sort: sort);
            foreach (var request in new[] { new CursorPageRequest(5, Sort: sort), cursor })
            {
                await ListChecks.AssertIndexedAsync(db,
                    GameListQueries.MySessionsFeed(db, players[0], null, null).ToCursorQuery(GameListQueries.MySessions, request),
                    "game_session_players", GameSessionPlayerConfiguration.PlayerSessionsIndex);
            }
        }
    }

    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();

    private static JsonElement J<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    private static string Before(string? cursor) => cursor is null ? string.Empty : $"&before={Uri.EscapeDataString(cursor)}";

    private static async Task AnalyzeAsync(GameDbContext db, params Type[] entities)
    {
        foreach (var entity in entities)
        {
            // A table name cannot be a parameter; it comes from the model, not from input.
            var analyze = "VACUUM ANALYZE " + db.Model.FindEntityType(entity)!.GetTableName();
            await db.Database.ExecuteSqlRawAsync(analyze);
        }
    }

    private static async Task<IEnumerable<Guid>> IdsAsync(HttpClient client, string url)
        => (await PageAsync<SessionRow>(client, url)).Items.Select(s => s.Id);

    private static async Task<CursorPage<T>> PageAsync<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<CursorPage<T>>())!;
    }

    private static async Task<(string Field, string Code)> ErrorAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray().Single();
        return (error.GetProperty("field").GetString()!, error.GetProperty("code").GetString()!);
    }

    private sealed record SessionRow(Guid Id, string Status, string GameType);
}
