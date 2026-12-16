namespace OrderFlow.Core.Modules.Auth.Application.Abstractions;

public interface ILoginLimit
{
    /// <summary>Counts an attempt, and returns false if there were too many for this e-mail.</summary>
    /// <param name="email">Already normalized.</param>
    bool TryEnter(string email);
}
