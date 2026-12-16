using OrderFlow.Core.Modules.Auth.Application;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.UnitTests.Auth;

public sealed class LoginUseCaseTests
{
    private readonly FakeAuth _auth = new();

    public LoginUseCaseTests() =>
        _auth.Users.Add(User.Create(Guid.NewGuid(), "Maria", "maria@example.com", "hash of right", _auth.Now));

    [Fact]
    public async Task Right_password_opens_a_session_whose_token_is_not_stored()
    {
        var result = await LoginAsync("Maria@example.com ", "right");

        var session = result.Should().BeOfType<LoginResult.LoggedIn>().Which.Session;
        session.RefreshToken.Should().HaveLength(43, "it has 256 bits in base64url");
        session.ToString().Should().NotContain(session.RefreshToken);
        _auth.Sessions.Should().ContainSingle().Which.Tokens
            .Should().ContainSingle().Which.Hash.Should().HaveLength(64).And.NotContain(session.RefreshToken);
        _auth.Saves.Should().Be(1);
    }

    /// <summary>Otherwise the time of the response would tell which e-mails exist.</summary>
    [Theory]
    [InlineData("maria@example.com", "hash of right")]
    [InlineData("nobody@example.com", null)]
    public async Task Password_is_always_checked(string email, string? hash)
    {
        (await LoginAsync(email, "wrong")).Should().Be(new LoginResult.WrongCredentials());

        _auth.Checked.Should().Equal(hash);
        _auth.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Too_many_attempts_stop_before_the_password_is_checked()
    {
        _auth.LimitReached = true;

        (await LoginAsync("maria@example.com", "right")).Should().Be(new LoginResult.TooManyAttempts());

        _auth.Checked.Should().BeEmpty();
        _auth.Attempts.Should().Equal("maria@example.com");
    }

    [Fact]
    public async Task Hash_with_a_lower_cost_is_replaced()
    {
        _auth.HashesAreOld = true;

        await LoginAsync("maria@example.com", "right");

        _auth.Users.Single().PasswordHash.Should().Be("new hash of right");
    }

    [Fact]
    public async Task Invalid_input_is_not_an_attempt()
    {
        (await LoginAsync(" ", null)).Should().BeOfType<LoginResult.Invalid>()
            .Which.Errors.Keys.Should().Equal("email", "password");

        _auth.Attempts.Should().BeEmpty();
    }

    private Task<LoginResult> LoginAsync(string? email, string? password) =>
        new LoginUseCase(_auth, _auth, _auth, _auth, _auth, _auth)
            .ExecuteAsync(new LoginCommand(email, password), CancellationToken.None);
}
