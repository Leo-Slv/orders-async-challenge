namespace OrderFlow.Core.Modules.Auth.Application;

public sealed class SessionChangedException(Exception innerException)
    : Exception("The session was changed by another request.", innerException);
