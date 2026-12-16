using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace OrderFlow.Core.Modules.Auth.Application;

internal static class RefreshTokenValue
{
    private const int Size = 32;

    public static string Create() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Size));

    /// <summary>A fast hash is enough: unlike a password, a random value of this size cannot be guessed.</summary>
    public static string Hash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
