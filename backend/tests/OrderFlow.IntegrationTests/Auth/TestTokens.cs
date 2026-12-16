using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace OrderFlow.IntegrationTests.Auth;

/// <summary>Tokens made by the tests, with the key that they give to the API.</summary>
internal static class TestTokens
{
    public const string SigningKey = "a-key-that-only-the-tests-use-000";

    /// <summary>Outlives any test, including those that stop the clock on a past date.</summary>
    public static readonly string Valid = Create(DateTime.UtcNow.AddYears(10));

    public static string Create(
        DateTime expires,
        string key = SigningKey,
        string issuer = "orderflow-api",
        string audience = "orderflow-web") =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())]),
            NotBefore = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            IssuedAt = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256),
        });

    /// <summary>With the contents of a valid one, but signed by nobody.</summary>
    public static string CreateUnsigned()
    {
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");

        return $"{header}.{Valid.Split('.')[1]}.";
    }
}
