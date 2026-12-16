namespace OrderFlow.Core.Modules.Auth.Application;

public sealed class EmailTakenException(Exception innerException)
    : Exception("There is already a user with this e-mail.", innerException);
