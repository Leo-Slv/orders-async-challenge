using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;

namespace OrderFlow.Api.Modules.Auth.Infrastructure;

/// <summary>
/// PBKDF2 with HMAC-SHA512 and a salt of 128 bits, from ASP.NET Core. The cost is stored in each hash, so it
/// can be increased without invalidating the passwords.
/// </summary>
internal sealed class PasswordHasher : IPasswordHasher
{
    private const int Iterations = 210_000;

    // The class asks for a user, but does not use it.
    private static readonly object NoUser = new();

    private readonly PasswordHasher<object> _hasher =
        new(Options.Create(new PasswordHasherOptions { IterationCount = Iterations }));

    private readonly string _hashOfNobody;

    public PasswordHasher() => _hashOfNobody = Hash(Guid.NewGuid().ToString());

    public string Hash(string password) => _hasher.HashPassword(NoUser, password);

    public PasswordCheck Check(string? hash, string password)
    {
        var result = _hasher.VerifyHashedPassword(NoUser, hash ?? _hashOfNobody, password);

        return hash is null ? PasswordCheck.Wrong : result switch
        {
            PasswordVerificationResult.Success => PasswordCheck.Right,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.RightWithOldHash,
            _ => PasswordCheck.Wrong,
        };
    }
}
