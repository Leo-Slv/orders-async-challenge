using System.Net;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Auth;

/// <summary>The life of a session in the real database, from the login to its end.</summary>
public sealed class SessionTests(PostgresServer postgres)
{
    [Fact]
    public async Task Access_token_expires_and_the_session_gives_another()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var session = await api.RegisterAsync();

        api.Clock.Now += TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1);
        (await api.GetOrdersAsync(session.AccessToken)).Should().Be(HttpStatusCode.OK);
        api.Clock.Now += TimeSpan.FromSeconds(1);
        (await api.GetOrdersAsync(session.AccessToken)).Should().Be(HttpStatusCode.Unauthorized, "there is no tolerance");

        var renewed = await api.RefreshAsync(session.RefreshToken);

        renewed.Status.Should().Be(HttpStatusCode.OK);
        renewed.RefreshToken.Should().NotBe(session.RefreshToken);
        renewed.CacheControl.Should().Contain("no-store");
        (await api.GetOrdersAsync(renewed.AccessToken)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Token_used_a_moment_ago_is_refused_without_ending_the_session()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var session = await api.RegisterAsync();
        var renewed = await api.RefreshAsync(session.RefreshToken);

        api.Clock.Now += TimeSpan.FromSeconds(9);
        var repeated = await api.RefreshAsync(session.RefreshToken);

        repeated.Status.Should().Be(HttpStatusCode.Conflict);
        repeated.Code.Should().Be("refresh_conflict");
        repeated.Cookie.Should().BeNull("the browser may already have the new one");
        (await api.RefreshAsync(renewed.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Token_reused_later_ends_the_session_including_its_newest_token()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var session = await api.RegisterAsync();
        var other = await api.LoginAsync();
        var second = await api.RefreshAsync(session.RefreshToken);
        var third = await api.RefreshAsync(second.RefreshToken);

        api.Clock.Now += TimeSpan.FromSeconds(10);
        var reused = await api.RefreshAsync(session.RefreshToken);

        reused.Status.Should().Be(HttpStatusCode.Unauthorized);
        reused.Code.Should().Be("session_expired");
        reused.DeletesCookie.Should().BeTrue();
        (await api.RefreshAsync(third.RefreshToken)).Code.Should().Be("session_expired");
        (await api.RefreshAsync(other.RefreshToken)).Status.Should().Be(HttpStatusCode.OK, "it is another session");
    }

    [Fact]
    public async Task Simultaneous_renewals_with_the_same_token_give_a_single_new_one()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var session = await api.RegisterAsync();

        var renewals = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => api.RefreshAsync(session.RefreshToken)));

        var renewed = renewals.Should().ContainSingle(renewal => renewal.Status == HttpStatusCode.OK).Subject;
        renewals.Where(renewal => renewal != renewed)
            .Should().OnlyContain(renewal => renewal.Status == HttpStatusCode.Conflict);
        (await api.QueryAsync("SELECT count(*) FROM auth.refresh_tokens WHERE used_at IS NULL")).Should().Equal("1");
        (await api.RefreshAsync(renewed.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Session_lasts_seven_days_however_many_times_it_is_renewed()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var session = await api.RegisterAsync();
        var end = api.Clock.Now.AddDays(7);

        api.Clock.Now = end.AddSeconds(-1);
        var renewed = await api.RefreshAsync(session.RefreshToken);
        renewed.Status.Should().Be(HttpStatusCode.OK);
        renewed.Cookie!.Expires.Should().BeCloseTo(end, TimeSpan.FromSeconds(1));

        api.Clock.Now = end;
        (await api.RefreshAsync(renewed.RefreshToken)).Code.Should().Be("session_expired");

        (await api.LoginAsync()).Status.Should().Be(HttpStatusCode.OK);
        (await api.QueryAsync("SELECT count(*) FROM auth.sessions")).Should().Equal(["1"], "the expired one is removed");
    }

    [Fact]
    public async Task Logout_ends_the_session_on_the_server()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var session = await api.RegisterAsync();

        var loggedOut = await api.LogoutAsync(session.RefreshToken);

        loggedOut.Status.Should().Be(HttpStatusCode.NoContent);
        loggedOut.DeletesCookie.Should().BeTrue();
        (await api.RefreshAsync(session.RefreshToken)).Code.Should().Be("session_expired");
        (await api.LogoutAsync(session.RefreshToken)).Status.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>Whichever comes first, nothing usable is left behind.</summary>
    [Fact]
    public async Task Logout_at_the_same_time_as_a_renewal_also_ends_the_session()
    {
        await using var api = await AuthApi.StartAsync(postgres);

        for (var time = 0; time < 10; time++)
        {
            var session = await api.RegisterAsync(email: $"user{time}@example.com");
            var renewing = api.RefreshAsync(session.RefreshToken);
            var leaving = api.LogoutAsync(session.RefreshToken);
            await Task.WhenAll(renewing, leaving);

            (await leaving).Status.Should().Be(HttpStatusCode.NoContent);
        }

        (await api.QueryAsync("SELECT count(*) FROM auth.sessions WHERE revoked_at IS NULL")).Should().Equal("0");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    public async Task Without_a_known_token_there_is_no_session(string? token)
    {
        await using var api = await AuthApi.StartAsync(postgres);

        (await api.RefreshAsync(token)).Code.Should().Be("session_expired");
        (await api.LogoutAsync(token)).Status.Should().Be(HttpStatusCode.NoContent);
    }
}
