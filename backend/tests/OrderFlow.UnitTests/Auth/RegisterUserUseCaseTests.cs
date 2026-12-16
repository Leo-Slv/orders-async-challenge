using OrderFlow.Core.Modules.Auth.Application;

namespace OrderFlow.UnitTests.Auth;

public sealed class RegisterUserUseCaseTests
{
    private readonly FakeAuth _auth = new();

    [Theory]
    [InlineData(" ", "a@b.com", "12345678", "name", "O nome não pode ficar em branco.")]
    [InlineData(null, "a@b.com", "12345678", "name", "Informe o nome como texto.")]
    [InlineData("a\nb", "a@b.com", "12345678", "name", "O nome não pode ter caracteres de controle.")]
    [InlineData("a", "", "12345678", "email", "O e-mail não pode ficar em branco.")]
    [InlineData("a", "voce@", "12345678", "email", "Informe um e-mail válido, como voce@empresa.com.")]
    [InlineData("a", "a b@c.com", "12345678", "email", "Informe um e-mail válido, como voce@empresa.com.")]
    [InlineData("a", "a@b@c.com", "12345678", "email", "Informe um e-mail válido, como voce@empresa.com.")]
    [InlineData("a", "a@b.com.", "12345678", "email", "Informe um e-mail válido, como voce@empresa.com.")]
    [InlineData("a", "a@b.com", "", "password", "A senha não pode ficar em branco.")]
    [InlineData("a", "a@b.com", "1234567", "password", "A senha deve ter pelo menos 8 caracteres.")]
    [InlineData("a", "a@b.com", "😀😀😀😀😀😀😀", "password", "A senha deve ter pelo menos 8 caracteres.")]
    public async Task Each_rule_has_its_message(
        string? name, string? email, string? password, string field, string message)
    {
        var result = await RegisterAsync(name, email, password);

        var error = result.Should().BeOfType<RegisterUserResult.Invalid>().Which.Errors.Should().ContainSingle().Subject;
        error.Key.Should().Be(field);
        error.Value.Should().Equal(message);
        _auth.Users.Should().BeEmpty();
    }

    [Theory]
    [InlineData(100, 254, 128, true)]
    [InlineData(101, 255, 129, false)]
    public async Task Limits_are_inclusive(int name, int email, int password, bool accepted)
    {
        const string domain = "@example.com";

        var result = await RegisterAsync(
            new string('n', name), new string('e', email - domain.Length) + domain, new string('p', password));

        if (accepted)
        {
            result.Should().BeOfType<RegisterUserResult.Registered>();
        }
        else
        {
            result.Should().BeOfType<RegisterUserResult.Invalid>().Which.Errors.Should().HaveCount(3);
        }
    }

    [Fact]
    public async Task Spaces_are_part_of_the_password_but_not_of_the_name_or_the_email()
    {
        await RegisterAsync(" Maria ", " Maria@Example.com ", "        ");

        var user = _auth.Users.Should().ContainSingle().Subject;
        (user.Name, user.Email, user.PasswordHash).Should().Be(("Maria", "maria@example.com", "hash of         "));
    }

    [Fact]
    public async Task Email_of_another_user_is_refused_in_any_case()
    {
        await RegisterAsync("Maria", "maria@example.com", "12345678");

        (await RegisterAsync("Other", "MARIA@example.com", "12345678")).Should().Be(new RegisterUserResult.EmailTaken());

        _auth.Users.Should().ContainSingle();
    }

    [Fact]
    public void Commands_never_show_the_password()
    {
        new RegisterUserCommand("a", "b", "secret").ToString().Should().NotContain("secret");
        new LoginCommand("b", "secret").ToString().Should().NotContain("secret");
    }

    private Task<RegisterUserResult> RegisterAsync(string? name, string? email, string? password) =>
        new RegisterUserUseCase(_auth, _auth, _auth, _auth, _auth)
            .ExecuteAsync(new RegisterUserCommand(name, email, password), CancellationToken.None);
}
