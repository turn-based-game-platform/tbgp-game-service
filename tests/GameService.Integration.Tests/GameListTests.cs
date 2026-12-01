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
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;
using TurnBasedGame.GameService.Infrastructure.Data.Configurations;
using TurnBasedGame.GameService.Infrastructure.Repositories;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>The game's lists, read by cursor or by page and filtered, and the indexes that serve them, by name.</summary>
[TestFixture]
public sealed class GameListTests : GameWebAppTestBase
{
    private const string MySessions = "/sessions/mine";
    private const string AdminSessions = "/admin/sessions";

    // The platform's answers to a refused request, as a client reads them.
    private const string ValidationFailed = "General.Validation";
    private const string BindingFailed = "General.BadRequest";
    private const string OutOfRange = "Validation.InclusiveBetween";

    // The last page of the largest size that still lies within the rows a registry is read by page.
    private const int DeepestFullPage = ListLimits.MaxOffsetRows / ListLimits.MaxLimit;

    [Test]
    public async Task History_ShouldWalkEveryTurnOnce_InStepOrder_KeepingWhatARollbackSuperseded()
    {
        TestLog.Arrange("eight turns, a rollback to step 6, and the seventh played again");
        var alice = Guid.CreateVersion7();
        var bob = Guid.CreateVersion7();
        var session = await SeedSessionAsync(alice, bob);
        for (var turn = 0; turn < 8; turn++)
        {
            await EndTurnAsync(session.Id, turn % 2 == 0 ? alice : bob);
        }

        using var admin = AsAdmin(Guid.CreateVersion7());
        (await admin.PostAsJsonAsync($"{AdminSessions}/{session.Id}/rollback", new { targetStepNumber = 6 })).EnsureSuccessStatusCode();
        await EndTurnAsync(session.Id, alice);

        TestLog.Act("the admin reads the history three turns at a time");
        var url = $"{AdminSessions}/{session.Id}/history";
        var walked = await ListChecks.WalkAsync(
            async cursor => (await HistoryAsync(admin, $"{url}?limit=3" + After(cursor))).Turns,
            turn => turn.Id);
        var states = (await HistoryAsync(admin, url)).States;

        TestLog.Assert("every turn once, by step, the superseded ones kept and marked; the transitions newest first");
        walked.Select(t => t.StepNumber).Should().Equal(1, 2, 3, 4, 5, 6, 7, 7, 8);
        walked.Where(t => t.IsSuperseded).Select(t => t.StepNumber).Should().Equal(7, 8);
        states.Select(s => s.TransitionType).Should().Equal(nameof(SessionTransitionType.RolledBackTo), nameof(SessionTransitionType.Normal));
    }

    [Test]
    public async Task History_ShouldRefuseABadLimitSortOrCursor_UnderItsField()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());
        using var admin = AsAdmin(Guid.CreateVersion7());
        var url = $"{AdminSessions}/{session.Id}/history";

        (await ErrorAsync(admin, $"{url}?limit=0")).Should().Be(("limit", OutOfRange));
        (await ErrorAsync(admin, $"{url}?limit=101")).Should().Be(("limit", OutOfRange));
        (await ErrorAsync(admin, $"{url}?sort=occurredAt")).Should().Be(("sort", ListErrorCodes.SortNotAllowed));

        // A cursor of another order is not this feed's: it is refused under the parameter it was sent in.
        var foreign = new PageCursor("name,id", [JsonSerializer.SerializeToElement("a")], Guid.CreateVersion7()).Encode();
        (await ErrorAsync(admin, $"{url}?after={Uri.EscapeDataString(foreign)}")).Should().Be(("after", ListErrorCodes.InvalidCursor));
    }

    [Test]
    public async Task History_ShouldBeServedByItsIndex()
    {
        // Which index the planner takes depends on the statistics, so the table holds what a live one would — many sessions,
        // a few dozen turns each — vacuumed and analyzed as autovacuum keeps it.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        // The turns are their sessions' — the database holds each to its session.
        var stub = scope.ServiceProvider.GetRequiredService<IGameProcessorRegistry>().Get(StubGameProcessor.GameTypeKey);
        var created = Enumerable.Range(0, 200)
            .Select(_ => GameSession.CreateFromInvite(
                stub, Guid.CreateVersion7(), EmptyJson.Object, Guid.CreateVersion7(), Guid.CreateVersion7(), DateTime.UtcNow))
            .ToList();
        db.GameSessions.AddRange(created);
        var sessions = created.Select(s => s.Id).ToList();
        foreach (var session in sessions)
        {
            for (var step = 1; step <= 30; step++)
            {
                db.TurnHistory.Add(TurnHistory.Record(session, step, Guid.CreateVersion7(), TurnAction.EndTurn.Type, null, EmptyJson.Object, null, DateTime.UtcNow));
            }
        }

        await db.SaveChangesAsync();
        await AnalyzeAsync(db, typeof(TurnHistory));

        foreach (var sort in new[] { GameLists.StepNumber, "-" + GameLists.StepNumber })
        {
            var first = await GameListQueries.TurnFeed(db, sessions[0]).ToCursorPageAsync(GameListQueries.Turns, new CursorPageRequest(5, Sort: sort));
            var cursor = sort.StartsWith('-') ? new CursorPageRequest(5, Before: first.NextCursor, Sort: sort)
                : new CursorPageRequest(5, After: first.NextCursor, Sort: sort);
            foreach (var request in new[] { new CursorPageRequest(5, Sort: sort), cursor })
            {
                await ListChecks.AssertIndexedAsync(db,
                    GameListQueries.TurnFeed(db, sessions[0]).ToCursorQuery(GameListQueries.Turns, request),
                    "turn_history", TurnHistoryConfiguration.FeedIndex);
            }
        }
    }

    [Test]
    public async Task AdminSessions_ShouldListEveryStatus_NewestFirst_InPagesWithATotal()
    {
        TestLog.Arrange("three games — finished, in play, in setup — the newest in the database");
        var alice = Guid.CreateVersion7();
        var finished = await SeedFinishedAsync(alice);
        var playing = await SeedSessionAsync(alice, Guid.CreateVersion7());
        var inSetup = await SeedSessionAsync(BattleshipProcessor.GameTypeKey, J(new BattleshipConfig(10)), alice, Guid.CreateVersion7());

        TestLog.Act("the admin reads the first two pages of two");
        using var admin = AsAdmin(Guid.CreateVersion7());
        var first = await RegistryAsync(admin, "pageSize=2");
        var second = await RegistryAsync(admin, "page=2&pageSize=2");

        TestLog.Assert("all three, newest first, each with its status and the total of the list");
        var newest = first.Items.Concat(second.Items).Take(3).ToList();
        newest.Select(s => s.Id).Should().Equal(inSetup.Id, playing.Id, finished.Id);
        newest.Select(s => s.Status).Should().Equal(
            nameof(GameSessionStatus.Setup), nameof(GameSessionStatus.InProgress), nameof(GameSessionStatus.Finished));
        first.TotalItems.Should().BeGreaterThanOrEqualTo(3);
        first.Page.Should().Be(1);
        second.Page.Should().Be(2);
    }

    [Test]
    public async Task AdminSessions_ShouldFilterByStatusAndGame()
    {
        TestLog.Arrange("a stub game finished, Tic-Tac-Toe in play, Battleship in setup");
        var alice = Guid.CreateVersion7();
        var finished = await SeedFinishedAsync(alice);
        var ticTacToe = await SeedSessionAsync(TicTacToeProcessor.GameTypeKey, J(new TicTacToeProposal(3)), alice, Guid.CreateVersion7());
        var inSetup = await SeedSessionAsync(BattleshipProcessor.GameTypeKey, J(new BattleshipConfig(10)), alice, Guid.CreateVersion7());

        TestLog.Act("the admin narrows the registry by a status, by a game, and by both");
        using var admin = AsAdmin(Guid.CreateVersion7());
        var ofStatus = await RegistryAsync(admin, $"status={GameSessionStatus.Setup}&pageSize=100");
        var ofGame = await RegistryAsync(admin, $"gameType={TicTacToeProcessor.GameTypeKey}&pageSize=100");
        var ofBoth = await RegistryAsync(admin, $"status={GameSessionStatus.Finished}&gameType={StubGameProcessor.GameTypeKey}");

        TestLog.Assert("each filter leaves only its games, the newest of them first");
        ofStatus.Items.Should().OnlyContain(s => s.Status == nameof(GameSessionStatus.Setup));
        ofStatus.Items[0].Id.Should().Be(inSetup.Id);
        ofGame.Items.Should().OnlyContain(s => s.GameType == TicTacToeProcessor.GameTypeKey);
        ofGame.Items[0].Id.Should().Be(ticTacToe.Id);
        ofBoth.Items.Should().OnlyContain(s => s.Status == nameof(GameSessionStatus.Finished) && s.GameType == StubGameProcessor.GameTypeKey);
        ofBoth.Items[0].Id.Should().Be(finished.Id);
    }

    [Test]
    public async Task AdminSessions_ShouldOrderByWhenGamesEnded()
    {
        TestLog.Arrange("the older game ends last");
        var alice = Guid.CreateVersion7();
        var older = await SeedSessionAsync(alice, Guid.CreateVersion7());
        var newer = await SeedFinishedAsync(alice);
        await FinishAsync(older.Id, alice);

        TestLog.Act("the admin lists the finished games by when they ended");
        using var admin = AsAdmin(Guid.CreateVersion7());
        var page = await RegistryAsync(admin, $"status={GameSessionStatus.Finished}&sort=-finishedAt&pageSize=2");

        TestLog.Assert("the game that ended last comes first, though it started earlier");
        page.Items.Select(s => s.Id).Should().Equal(older.Id, newer.Id);
    }

    // A game not finished has no end yet: it ends after every finished one — first when the latest ends come first, last
    // when the earliest do (the database's own place of a missing value, which one index serves both ways).
    [Test]
    public async Task AdminSessions_ByWhenGamesEnded_ShouldTakeAGameNotFinishedAsEndingLast()
    {
        TestLog.Arrange("a finished game and one still played");
        var alice = Guid.CreateVersion7();
        await SeedFinishedAsync(alice);
        await SeedSessionAsync(alice, Guid.CreateVersion7());

        TestLog.Act("the admin lists the games by when they ended, the latest first and the earliest first");
        using var admin = AsAdmin(Guid.CreateVersion7());
        var latestFirst = await RegistryAsync(admin, $"sort=-finishedAt&pageSize={ListLimits.MaxLimit}");
        var earliestFirst = await RegistryAsync(admin, $"sort=finishedAt&pageSize={ListLimits.MaxLimit}");

        TestLog.Assert("the games not finished before the finished ones; the other way round, after them");
        latestFirst.Items[0].FinishedAtUtc.Should().BeNull();
        latestFirst.Items.SkipWhile(s => s.FinishedAtUtc is null).Should().OnlyContain(s => s.FinishedAtUtc != null);
        earliestFirst.Items[0].FinishedAtUtc.Should().NotBeNull();
        earliestFirst.Items.SkipWhile(s => s.FinishedAtUtc is not null).Should().OnlyContain(s => s.FinishedAtUtc == null);
    }

    [Test]
    public async Task AdminSessions_ShouldRefuseABadPageSortOrStatus_UnderItsField()
    {
        using var admin = AsAdmin(Guid.CreateVersion7());

        (await ErrorAsync(admin, $"{AdminSessions}?page=0")).Should().Be(("page", "Validation.GreaterThanOrEqual"));
        (await ErrorAsync(admin, $"{AdminSessions}?pageSize=101")).Should().Be(("pageSize", OutOfRange));
        (await ErrorAsync(admin, $"{AdminSessions}?sort=status")).Should().Be(("sort", ListErrorCodes.SortNotAllowed));
        (await ErrorAsync(admin, $"{AdminSessions}?status=9", BindingFailed)).Should().Be(("status", "Request.InvalidValue"));
    }

    // A registry is read by page only so deep: past it the database would walk every row before the page to throw them away.
    [TestCase(DeepestFullPage + 1, ListLimits.MaxLimit)]
    [TestCase(int.MaxValue, 1)]
    public async Task AdminSessions_ShouldRefuseAPageDeeperThanTheRegistryReads_UnderPage(int page, int pageSize)
    {
        using var admin = AsAdmin(Guid.CreateVersion7());

        (await ErrorAsync(admin, $"{AdminSessions}?page={page}&pageSize={pageSize}")).Should().Be(("page", ListErrorCodes.PageTooDeep));
    }

    [Test]
    public async Task AdminSessions_ShouldReadTheDeepestPageTheRegistryAllows()
    {
        using var admin = AsAdmin(Guid.CreateVersion7());

        (await RegistryAsync(admin, $"page={DeepestFullPage}&pageSize={ListLimits.MaxLimit}")).Page.Should().Be(DeepestFullPage);
    }

    [Test]
    public async Task AdminSessions_ShouldBeServedByTheirIndexes()
    {
        // Which index the planner takes depends on the statistics, so the table holds what a live one would — the games in
        // play a small share of all there ever were, one game far rarer than another (for a common value the primary key,
        // read backward and filtered, is as good) — vacuumed and analyzed as autovacuum keeps it.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var processors = scope.ServiceProvider.GetRequiredService<IGameProcessorRegistry>();
        var adminId = Guid.CreateVersion7();
        for (var i = 0; i < 1000; i++)
        {
            var session = i % 40 == 1
                ? GameSession.CreateFromInvite(processors.Get(TicTacToeProcessor.GameTypeKey), Guid.CreateVersion7(), J(new TicTacToeProposal(3)), Guid.CreateVersion7(), Guid.CreateVersion7(), DateTime.UtcNow)
                : GameSession.CreateFromInvite(processors.Get(StubGameProcessor.GameTypeKey), Guid.CreateVersion7(), EmptyJson.Object, Guid.CreateVersion7(), Guid.CreateVersion7(), DateTime.UtcNow);
            if (i % 50 != 0)
            {
                session.ForceFinish(adminId, DateTime.UtcNow).IsSuccess.Should().BeTrue();
            }

            db.GameSessions.Add(session);
        }

        await db.SaveChangesAsync();
        await AnalyzeAsync(db, typeof(GameSession));

        foreach (var (status, gameType, sort, index) in new (GameSessionStatus?, string?, string?, string)[]
        {
            (GameSessionStatus.InProgress, null, null, GameSessionConfiguration.StatusIndex),
            (null, TicTacToeProcessor.GameTypeKey, null, GameSessionConfiguration.GameTypeIndex),
            (null, null, "-" + GameLists.FinishedAt, GameSessionConfiguration.FinishedIndex),
        })
        {
            await ListChecks.AssertIndexedAsync(db,
                GameListQueries.AdminRegistry(db, status, gameType).ToOffsetQuery(GameListQueries.AdminSessions, new OffsetPageRequest(Sort: sort)),
                "game_sessions", index);
        }
    }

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

        (await ErrorAsync(client, $"{MySessions}?limit=0")).Should().Be(("limit", OutOfRange));
        (await ErrorAsync(client, $"{MySessions}?limit=101")).Should().Be(("limit", OutOfRange));
        (await ErrorAsync(client, $"{MySessions}?sort=createdAt")).Should().Be(("sort", ListErrorCodes.SortNotAllowed));
        (await ErrorAsync(client, $"{MySessions}?status=9", BindingFailed)).Should().Be(("status", "Request.InvalidValue"));

        // A cursor of another order is not this feed's: it is refused under the parameter it was sent in.
        var foreign = new PageCursor("name,id", [JsonSerializer.SerializeToElement("a")], Guid.CreateVersion7()).Encode();
        (await ErrorAsync(client, $"{MySessions}?after={Uri.EscapeDataString(foreign)}"))
            .Should().Be(("after", ListErrorCodes.InvalidCursor));
    }

    [TestCase("inprogress")]
    [TestCase("Bogus")]
    [TestCase("Aborted")] // how a game ended is its end kind; its status is then Finished
    [TestCase("1")] // a number that names a member
    public async Task MySessions_ShouldRefuseAStatusTheResponsesNeverSpell(string status)
    {
        using var client = AsPlayer(Guid.CreateVersion7());

        (await ErrorAsync(client, $"{MySessions}?status={status}", BindingFailed)).Should().Be(("status", "Request.InvalidValue"));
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
                processor, Guid.CreateVersion7(), EmptyJson.Object, players[i % players.Count], players[(i + 1) % players.Count],
                DateTime.UtcNow));
        }

        await db.SaveChangesAsync();
        await AnalyzeAsync(db, typeof(GameSession), typeof(GameSessionPlayer));

        foreach (var sort in new[] { "-id", "id" })
        {
            var first = await GameListQueries.MySeatsFeed(db, players[0], null, null)
                .ToCursorPageAsync(GameListQueries.MySeats, new CursorPageRequest(5, Sort: sort));
            var cursor = sort.StartsWith('-') ? new CursorPageRequest(5, Before: first.NextCursor, Sort: sort)
                : new CursorPageRequest(5, After: first.NextCursor, Sort: sort);
            foreach (var request in new[] { new CursorPageRequest(5, Sort: sort), cursor })
            {
                var plan = await ListChecks.AssertIndexedAsync(db,
                    GameListQueries.MySeatsFeed(db, players[0], null, null).ToCursorQuery(GameListQueries.MySeats, request),
                    "game_session_players", GameSessionPlayerConfiguration.PlayerSessionsIndex);
                plan.Should().NotContain("game_sessions", "a page reads only the player's own rows, however deep the cursor is");
            }

            // A filter — a status, a game, or both — is read off the same rows.
            foreach (var (status, gameType) in new (GameSessionStatus?, string?)[]
            {
                (GameSessionStatus.InProgress, null),
                (null, TicTacToeProcessor.GameTypeKey),
                (GameSessionStatus.InProgress, TicTacToeProcessor.GameTypeKey),
            })
            {
                await ListChecks.AssertIndexedAsync(db,
                    GameListQueries.MySeatsFeed(db, players[0], status, gameType).ToCursorQuery(GameListQueries.MySeats, cursor),
                    "game_session_players", GameSessionPlayerConfiguration.PlayerSessionsIndex);
            }
        }
    }

    [Test]
    public async Task ASession_ShouldBeReadByItsIndexes_WithItsSeats_ItsTransitions_AndByItsInvite()
    {
        // Which index the planner takes depends on the statistics, so the tables hold what live ones would — many games of
        // two seats, one or two transitions each — vacuumed and analyzed as autovacuum keeps them.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var stub = scope.ServiceProvider.GetRequiredService<IGameProcessorRegistry>().Get(StubGameProcessor.GameTypeKey);
        var adminId = Guid.CreateVersion7();
        var sessions = new List<GameSession>();
        for (var i = 0; i < 1000; i++)
        {
            var session = GameSession.CreateFromInvite(
                stub, Guid.CreateVersion7(), EmptyJson.Object, Guid.CreateVersion7(), Guid.CreateVersion7(), DateTime.UtcNow);
            if (i % 2 == 0)
            {
                session.ForceFinish(adminId, DateTime.UtcNow).IsSuccess.Should().BeTrue();
            }

            sessions.Add(session);
        }

        db.GameSessions.AddRange(sessions);
        await db.SaveChangesAsync();
        await AnalyzeAsync(db, typeof(GameSession), typeof(GameSessionPlayer), typeof(SessionStateHistory));
        var one = sessions[^1];

        // The session with its seats, as a command loads it (the first one found).
        var withSeats = GameSessionQueries.WithSeats(db, one.Id).Take(1);
        await ListChecks.AssertIndexedAsync(db, withSeats, "game_sessions", ModelIndexes.PrimaryKeyOf<GameSession>(db));
        await ListChecks.AssertIndexedAsync(db, withSeats, "game_session_players",
            ModelIndexes.On<GameSessionPlayer>(db, nameof(GameSessionPlayer.GameSessionId)));

        // Its status transitions, as the admin's history reads them.
        await ListChecks.AssertIndexedAsync(db, GameListQueries.Transitions(db, one.Id), "session_state_history",
            ModelIndexes.On<SessionStateHistory>(db, nameof(SessionStateHistory.GameSessionId)));

        // The check of one session per invite, as the consumer asks it.
        await ListChecks.AssertIndexedAsync(db, GameSessionQueries.OfOrigin(db, one.OriginType, one.OriginId), "game_sessions",
            ModelIndexes.On<GameSession>(db, nameof(GameSession.OriginType), nameof(GameSession.OriginId)));
    }

    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();

    private static JsonElement J<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    private static string Before(string? cursor) => cursor is null ? string.Empty : $"&before={Uri.EscapeDataString(cursor)}";

    private static string After(string? cursor) => cursor is null ? string.Empty : $"&after={Uri.EscapeDataString(cursor)}";

    private async Task EndTurnAsync(Guid sessionId, Guid player)
    {
        using var client = AsPlayer(player);
        (await client.PostAsJsonAsync($"/sessions/{sessionId}/turns", new { action = "EndTurn" })).EnsureSuccessStatusCode();
    }

    private static async Task<HistoryBody> HistoryAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<HistoryBody>())!;
    }

    private async Task<GameSession> SeedFinishedAsync(Guid firstToMove)
    {
        var session = await SeedSessionAsync(firstToMove, Guid.CreateVersion7());
        await FinishAsync(session.Id, firstToMove);
        return session;
    }

    private async Task FinishAsync(Guid sessionId, Guid firstToMove)
    {
        using var client = AsPlayer(firstToMove);
        (await client.PostAsJsonAsync($"/sessions/{sessionId}/turns", new { action = "Finish" })).EnsureSuccessStatusCode();
    }

    private static async Task<RegistryPage> RegistryAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"{AdminSessions}?{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<RegistryPage>())!;
    }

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

    // The one entry of a refused request — its field and its code — in the platform's problem: a value the validator
    // refused, or one that could not be bound.
    private static async Task<(string Field, string Code)> ErrorAsync(HttpClient client, string url, string errorCode = ValidationFailed)
    {
        var response = await client.GetAsync(url);
        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, errorCode);
        var error = problem.GetProperty("errors").EnumerateArray().Single();
        return (error.GetProperty("field").GetString()!, error.GetProperty("code").GetString()!);
    }

    private sealed record SessionRow(Guid Id, string Status, string GameType, DateTime? FinishedAtUtc);

    private sealed record RegistryPage(List<SessionRow> Items, int Page, int PageSize, long TotalItems);

    private sealed record TurnRow(Guid Id, int StepNumber, bool IsSuperseded);

    private sealed record StateRow(Guid Id, string TransitionType);

    private sealed record HistoryBody(CursorPage<TurnRow> Turns, List<StateRow> States);
}
