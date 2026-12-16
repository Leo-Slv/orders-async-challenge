namespace OrderFlow.Core.Modules.Auth.Application;

/// <summary>Input not yet validated. A null field is absent or could not be read.</summary>
public sealed record RegisterUserCommand(string? Name, string? Email, string? Password)
{
    // The generated one would show the password.
    public override string ToString() => nameof(RegisterUserCommand);
}
