using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// A session's time is the service's registered clock, whatever the machine's says: it is created at the clock's now,
/// each turn and each transition is journaled at it, and a game ends at it.
/// </summary>
[TestFixture]
public sealed class SessionClockTests : GameWebAppTestBase
{
    private static readonly DateTime Start = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeTimeProvider _clock = new(Start);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    [Test]
    public async Task ASession_ShouldKeepItsTimeByTheServicesClock()
    {
        var alice = Guid.CreateVersion7();
        var bob = Guid.CreateVersion7();
        TestLog.Arrange("a game created at the clock's now");
        var session = await SeedSessionAsync(alice, bob);
        using var asAlice = AsPlayer(alice);
        using var admin = AsAdmin(Guid.CreateVersion7());

        TestLog.Act("a turn a minute later, a rollback a minute after it, the end a minute after that");
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await asAlice.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = "EndTurn" })).EnsureSuccessStatusCode();
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await admin.PostAsJsonAsync($"/admin/sessions/{session.Id}/rollback", new { targetStepNumber = 0 })).EnsureSuccessStatusCode();
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await admin.PostAsync($"/admin/sessions/{session.Id}/force-finish", null)).EnsureSuccessStatusCode();

        TestLog.Assert("each moment is the clock's, not the machine's");
        var game = await asAlice.GetFromJsonAsync<JsonElement>($"/sessions/{session.Id}");
        game.GetProperty("createdAtUtc").GetDateTime().Should().Be(Start);
        game.GetProperty("finishedAtUtc").GetDateTime().Should().Be(Start.AddMinutes(3));

        var history = await admin.GetFromJsonAsync<JsonElement>($"/admin/sessions/{session.Id}/history");
        var turn = history.GetProperty("turns").GetProperty("items").EnumerateArray().Single();
        turn.GetProperty("occurredAtUtc").GetDateTime().Should().Be(Start.AddMinutes(1));
        var transitions = history.GetProperty("states").EnumerateArray()
            .ToDictionary(s => s.GetProperty("transitionType").GetString()!, s => s.GetProperty("occurredAtUtc").GetDateTime());
        transitions.Should().Equal(new Dictionary<string, DateTime>
        {
            ["Normal"] = Start,
            ["RolledBackTo"] = Start.AddMinutes(2),
            ["ForceFinished"] = Start.AddMinutes(3),
        });
    }
}
