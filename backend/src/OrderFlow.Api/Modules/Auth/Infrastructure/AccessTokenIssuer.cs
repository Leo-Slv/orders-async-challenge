using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace OrderFlow.Api.Modules.Auth.Infrastructure;

/// <param name="Value">Secret: only for the user it was issued to.</param>
/// <param name="Lifetime">Counted from now, so that the browser does not depend on its clock being right.</param>
public readonly record struct AccessToken(string Value, TimeSpan Lifetime)
{
    // The generated one would show the token.
    public override string ToString() => nameof(AccessToken);
}

/// <summary>Issues the tokens that <see cref="TokenAuthentication"/> accepts.</summary>
public sealed class AccessTokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();
    private readonly SigningCredentials _credentials;
    private readonly TimeSpan _lifetime;
    private readonly TimeProvider _clock;

    internal AccessTokenIssuer(JwtSettings settings, TimeProvider clock)
    {
        _credentials = new SigningCredentials(
            new SymmetricSecurityKey(settings.SigningKey), SecurityAlgorithms.HmacSha256);
        _lifetime = settings.Lifetime;
        _clock = clock;
    }

    /// <summary>The token says only who the user is: anyone who has it can read its contents.</summary>
    public AccessToken Issue(Guid userId)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = JwtSettings.Issuer,
            Audience = JwtSettings.Audience,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())]),
            IssuedAt = now,
            NotBefore = now,
            Expires = now + _lifetime,
            SigningCredentials = _credentials,
        });

        return new AccessToken(token, _lifetime);
    }
}
