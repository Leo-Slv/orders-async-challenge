using System.Net.Mail;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Core.Modules.Auth.Application;

/// <summary>The rules of the fields, with messages ready to be shown to the user.</summary>
public static class CredentialsValidator
{
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;

    private const string InvalidEmail = "Informe um e-mail válido, como voce@empresa.com.";

    internal static IReadOnlyDictionary<string, string[]> Validate(RegisterUserCommand command) => Collect(
        ("name", CheckName(command.Name)),
        ("email", CheckNewEmail(command.Email)),
        ("password", CheckNewPassword(command.Password)));

    /// <summary>Says nothing about the minimum length, which is a rule for new passwords.</summary>
    internal static IReadOnlyDictionary<string, string[]> Validate(LoginCommand command) => Collect(
        ("email", CheckEmail(command.Email)),
        ("password", CheckPassword(command.Password)));

    private static Dictionary<string, string[]> Collect(params (string Field, string? Error)[] checks) => checks
        .Where(check => check.Error is not null)
        .ToDictionary(check => check.Field, check => new[] { check.Error! });

    private static string? CheckName(string? value)
    {
        if (value is null)
        {
            return "Informe o nome como texto.";
        }

        var name = value.Trim();
        if (name.Length == 0)
        {
            return "O nome não pode ficar em branco.";
        }

        if (Count(name) > User.MaxNameLength)
        {
            return $"O nome deve ter no máximo {User.MaxNameLength} caracteres.";
        }

        return name.Any(char.IsControl) ? "O nome não pode ter caracteres de controle." : null;
    }

    private static string? CheckEmail(string? value)
    {
        if (value is null)
        {
            return "Informe o e-mail como texto.";
        }

        var email = value.Trim();
        if (email.Length == 0)
        {
            return "O e-mail não pode ficar em branco.";
        }

        if (Count(email) > User.MaxEmailLength)
        {
            return $"O e-mail deve ter no máximo {User.MaxEmailLength} caracteres.";
        }

        // PostgreSQL refuses some of them even in a search.
        return email.Any(char.IsControl) ? InvalidEmail : null;
    }

    private static string? CheckNewEmail(string? value) =>
        CheckEmail(value) ?? (IsAddress(value!.Trim()) ? null : InvalidEmail);

    // The parser also accepts a name before the address, which the comparison refuses.
    private static bool IsAddress(string email) =>
        !email.Any(char.IsWhiteSpace)
        && MailAddress.TryCreate(email, out var address)
        && address.Address == email
        && address.Host.Contains('.')
        && !address.Host.StartsWith('.')
        && !address.Host.EndsWith('.');

    private static string? CheckPassword(string? value) => value switch
    {
        null => "Informe a senha como texto.",
        "" => "A senha não pode ficar em branco.",
        _ when Count(value) > MaxPasswordLength => $"A senha deve ter no máximo {MaxPasswordLength} caracteres.",
        _ => null,
    };

    private static string? CheckNewPassword(string? value) =>
        CheckPassword(value)
        ?? (Count(value!) < MinPasswordLength ? $"A senha deve ter pelo menos {MinPasswordLength} caracteres." : null);

    // An emoji is one character, as in the screens, and not the two of string.Length.
    private static int Count(string text) => text.EnumerateRunes().Count();
}
