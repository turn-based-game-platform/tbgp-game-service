using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using NUnit.Framework;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// HTTP-level tests for the game endpoints: participant ownership on reads, turn
/// error mapping, and admin-scope enforcement (401 anonymous, 403 non-admin).
/// </summary>
[TestFixture]
public sealed class GameEndpointsTests : GameWebAppTestBase
{
    [Test]
    public async Task GetSession_AsParticipant_Returns200()
    {
        var inviter = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, Guid.CreateVersion7());

        using var client = AsPlayer(inviter);
        var response = await client.GetAsync($"/sessions/{session.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.Content.ReadFromJsonAsync<SessionDto>();
        dto!.Id.Should().Be(session.Id);
    }

    [Test]
    public async Task GetSession_AsNonParticipant_Returns404()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        using var client = AsPlayer(Guid.CreateVersion7()); // a stranger
        var response = await client.GetAsync($"/sessions/{session.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task GetSession_Anonymous_Returns401()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        using var client = Anonymous();
        var response = await client.GetAsync($"/sessions/{session.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task MakeTurn_InvalidAction_Returns400()
    {
        var inviter = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, Guid.CreateVersion7());

        using var client = AsPlayer(inviter); // inviter moves first
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = "Bogus" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task MakeTurn_NotYourTurn_Returns409()
    {
        var inviter = Guid.CreateVersion7();
        var invitee = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, invitee);

        using var client = AsPlayer(invitee); // it is the inviter's turn
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = "EndTurn" });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Test]
    public async Task AdminSessions_AsAdmin_Returns200()
    {
        using var client = AsAdmin(Guid.CreateVersion7());
        var response = await client.GetAsync("/admin/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task AdminSessions_AsNonAdmin_Returns403()
    {
        using var client = AsPlayer(Guid.CreateVersion7());
        var response = await client.GetAsync("/admin/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task AdminSessions_Anonymous_Returns401()
    {
        using var client = Anonymous();
        var response = await client.GetAsync("/admin/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private sealed record SessionDto(Guid Id, string Status);
}
