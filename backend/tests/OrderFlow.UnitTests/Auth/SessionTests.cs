using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.UnitTests.Auth;

public sealed class SessionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly Session _session = Session.Open(Guid.NewGuid(), Guid.NewGuid(), "first", Start);

    [Fact]
    public void Renewing_uses_the_token_and_adds_the_next_one()
    {
        _session.Renew("first", "second", Start.AddMinutes(1)).Should().Be(SessionRenewal.Renewed);

        _session.Tokens.Should().Equal(
            new RefreshToken("first", Start, UsedAt: Start.AddMinutes(1)),
            new RefreshToken("second", Start.AddMinutes(1)));
        _session.Version.Should().Be(2);
        _session.ExpiresAt.Should().Be(Start.AddDays(7), "renewing does not extend the session");
    }

    [Theory]
    [InlineData(0, SessionRenewal.JustUsed)]
    [InlineData(9_999, SessionRenewal.JustUsed)]
    [InlineData(10_000, SessionRenewal.Reused)]
    public void Used_token_never_gives_another(int milliseconds, SessionRenewal expected)
    {
        _session.Renew("first", "second", Start);

        _session.Renew("first", "third", Start.AddMilliseconds(milliseconds)).Should().Be(expected);

        _session.Tokens.Should().HaveCount(2);
        (_session.RevokedAt is not null).Should().Be(expected == SessionRenewal.Reused);
    }

    [Fact]
    public void Revoked_session_is_never_renewed()
    {
        _session.Revoke(Start).Should().BeTrue();
        _session.Revoke(Start.AddSeconds(1)).Should().BeFalse();

        _session.Renew("first", "second", Start.AddSeconds(2)).Should().Be(SessionRenewal.Ended);
        (_session.RevokedAt, _session.Version).Should().Be((Start, 2));
    }

    [Fact]
    public void Session_ends_exactly_at_its_expiration()
    {
        _session.Renew("first", "second", Start.AddDays(7).AddTicks(-1)).Should().Be(SessionRenewal.Renewed);
        _session.Renew("second", "third", Start.AddDays(7)).Should().Be(SessionRenewal.Ended);
    }

    [Fact]
    public void Token_of_another_session_is_a_mistake_of_the_caller() =>
        _session.Invoking(session => session.Renew("unknown", "second", Start)).Should().Throw<ArgumentException>();
}
