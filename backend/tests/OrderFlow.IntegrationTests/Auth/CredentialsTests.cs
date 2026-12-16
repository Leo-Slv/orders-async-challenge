using System.Net;
using System.Text.Json;
using Microsoft.Net.Http.Headers;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Auth;

public sealed class CredentialsTests(PostgresServer postgres)
{
    private const string InvalidCredentials =
        """{"title":"E-mail ou senha incorretos.","status":401,"code":"invalid_credentials"}""";

    [Fact]
    public async Task Registration_opens_a_session_that_reads_the_orders()
    {
        await using var api = await AuthApi.StartAsync(postgres);

        var registered = await api.RegisterAsync();

        registered.Status.Should().Be(HttpStatusCode.Created);
        using var body = JsonDocument.Parse(registered.Body);
        body.RootElement.EnumerateObject().Select(field => field.Name)
            .Should().Equal("accessToken", "expiresIn", "user");
        body.RootElement.GetProperty("expiresIn").GetInt32().Should().Be(900);
        body.RootElement.GetProperty("user").GetRawText().Should().Be("""{"name":"Maria Silva"}""");
        registered.Body.Should().NotContain(registered.RefreshToken);
        (await api.GetOrdersAsync(registered.AccessToken)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Login_accepts_the_email_in_any_case_and_opens_another_session()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var first = await api.RegisterAsync(email: " Maria@Example.com ");

        var second = await api.LoginAsync(email: "MARIA@example.COM ");

        second.Status.Should().Be(HttpStatusCode.OK);
        second.RefreshToken.Should().NotBe(first.RefreshToken);
        (await api.GetOrdersAsync(second.AccessToken)).Should().Be(HttpStatusCode.OK);
        (await api.QueryAsync("SELECT email FROM auth.users")).Should().Equal("maria@example.com");

        await api.LogoutAsync(second.RefreshToken);
        (await api.RefreshAsync(first.RefreshToken)).Status.Should().Be(HttpStatusCode.OK, "each browser has its own");
    }

    [Fact]
    public async Task Unknown_email_and_wrong_password_have_the_same_answer()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        await api.RegisterAsync();

        var wrongPassword = await api.LoginAsync(password: "another password");
        var unknownEmail = await api.LoginAsync(email: "joao@example.com");

        wrongPassword.Should().Be(unknownEmail);
        wrongPassword.Status.Should().Be(HttpStatusCode.Unauthorized);
        wrongPassword.Body.Should().Be(InvalidCredentials);
        wrongPassword.Cookie.Should().BeNull();
    }

    [Theory]
    [InlineData("http://localhost:3000", false)]
    [InlineData("https://example.com", true)]
    public async Task Cookie_is_out_of_reach_of_scripts_and_of_other_sites(string webOrigin, bool secure)
    {
        await using var api = await AuthApi.StartAsync(postgres, null, ("Cors:WebOrigin", webOrigin));

        using var request = new HttpRequestMessage(HttpMethod.Post, "/auth/register")
        {
            Content = new StringContent(
                """{"name":"Maria","email":"maria@example.com","password":"marked-password"}""",
                System.Text.Encoding.UTF8,
                "application/json"),
        };
        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var registered = await AuthResponse.ReadAsync(response);

        var cookie = registered.Cookie!;
        cookie.Name.Value.Should().Be("orderflow_refresh");
        cookie.HttpOnly.Should().BeTrue();
        cookie.SameSite.Should().Be(SameSiteMode.Strict);
        cookie.Path.Value.Should().Be("/auth");
        cookie.Domain.HasValue.Should().BeFalse();
        cookie.Secure.Should().Be(secure);
        cookie.Expires.Should().BeCloseTo(api.Clock.Now.AddDays(7), TimeSpan.FromSeconds(1));
        registered.CacheControl.Should().Contain("no-store");
    }

    [Theory]
    [InlineData("register", null, "name,email,password")]
    [InlineData("register", "{}", "name,email,password")]
    [InlineData("register", """{"name":" ","email":"maria@","password":"1234567"}""", "name,email,password")]
    [InlineData("register", """{"name":1,"email":[],"password":{}}""", "name,email,password")]
    [InlineData("register", """{"name":"a\u0000b","email":"a\u0000@b.com","password":"12345678"}""", "name,email")]
    [InlineData("register", """{"name":"Maria","email":"Maria <a@b.com>","password":"12345678"}""", "email")]
    [InlineData("register", """{"name":"Maria","email":"a@localhost","password":"12345678"}""", "email")]
    [InlineData("login", "{}", "email,password")]
    [InlineData("login", """{"email":" ","password":""}""", "email,password")]
    [InlineData("login", """{"email":"a\u0000@b.com","password":"1"}""", "email")]
    public async Task Invalid_fields_are_all_reported(string route, string? body, string fields)
    {
        await using var api = await AuthApi.StartAsync(postgres);

        var refused = await api.PostAsync($"/auth/{route}", body ?? "");

        refused.Status.Should().Be(HttpStatusCode.BadRequest);
        refused.Code.Should().Be("validation_error");
        refused.Cookie.Should().BeNull();
        if (body is not null)
        {
            using var json = JsonDocument.Parse(refused.Body);
            json.RootElement.GetProperty("errors").EnumerateObject().Select(field => field.Name)
                .Should().Equal(fields.Split(','));
        }
    }

    [Fact]
    public async Task Huge_fields_are_refused_before_any_work()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var huge = new string('a', 100_000);

        (await api.LoginAsync(email: $"{huge}@example.com")).Code.Should().Be("validation_error");
        (await api.LoginAsync(password: huge)).Code.Should().Be("validation_error");
        (await api.RegisterAsync(password: huge)).Code.Should().Be("validation_error");
    }

    [Fact]
    public async Task Email_belongs_to_a_single_user_even_when_registered_at_the_same_time()
    {
        await using var api = await AuthApi.StartAsync(postgres);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => api.RegisterAsync()));

        attempts.Count(attempt => attempt.Status == HttpStatusCode.Created).Should().Be(1);
        attempts.Where(attempt => attempt.Status != HttpStatusCode.Created).Should().AllSatisfy(attempt =>
        {
            attempt.Status.Should().Be(HttpStatusCode.Conflict);
            attempt.Code.Should().Be("email_already_registered");
            attempt.Cookie.Should().BeNull();
        });
        (await api.QueryAsync("SELECT count(*) FROM auth.users")).Should().Equal("1");
        (await api.QueryAsync("SELECT count(*) FROM auth.sessions")).Should().Equal("1");
    }

    [Fact]
    public async Task Sixth_login_with_the_same_email_is_refused_even_with_the_right_password()
    {
        await using var api = await AuthApi.StartAsync(postgres);
        var session = await api.RegisterAsync();
        await api.RegisterAsync(email: "joao@example.com");

        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await api.LoginAsync(email: attempt % 2 == 0 ? "maria@example.com" : " MARIA@example.com", "wrong"))
                .Code.Should().Be("invalid_credentials");
        }

        var limited = await api.LoginAsync();
        limited.Status.Should().Be(HttpStatusCode.TooManyRequests);
        limited.Code.Should().Be("login_rate_limited");
        limited.Cookie.Should().BeNull();
        (await api.LoginAsync(email: "joao@example.com")).Status.Should().Be(HttpStatusCode.OK);
        (await api.RefreshAsync(session.RefreshToken)).Status.Should().Be(HttpStatusCode.OK, "who is in stays in");
    }

    [Fact]
    public async Task Limit_does_not_tell_which_emails_exist()
    {
        await using var api = await AuthApi.StartAsync(postgres);

        var attempts = new List<AuthResponse>();
        for (var attempt = 0; attempt < 6; attempt++)
        {
            attempts.Add(await api.LoginAsync(email: "nobody@example.com"));
        }

        attempts.Take(5).Should().OnlyContain(attempt => attempt.Body == InvalidCredentials);
        attempts[5].Code.Should().Be("login_rate_limited");
    }
}
