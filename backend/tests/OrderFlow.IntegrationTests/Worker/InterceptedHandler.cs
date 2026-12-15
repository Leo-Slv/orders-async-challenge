using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Core.Modules.Messaging.Contracts;

namespace OrderFlow.IntegrationTests.Worker;

/// <summary>Runs code of the test around, or instead of, the real handler.</summary>
internal sealed class InterceptedHandler(
    IMessageHandler real,
    Func<IMessageHandler, ReceivedMessage, CancellationToken, Task> handle) : IMessageHandler
{
    public Task HandleAsync(ReceivedMessage message, CancellationToken cancellationToken) =>
        handle(real, message, cancellationToken);

    public static Action<IServiceCollection> Replace(
        Func<IMessageHandler, ReceivedMessage, CancellationToken, Task> handle) => services =>
        {
            var real = services.Single(service =>
                service.IsKeyedService && service.ServiceType == typeof(IMessageHandler));
            services.AddKeyedSingleton<IMessageHandler>(
                real.ServiceKey,
                (provider, _) => new InterceptedHandler(
                    (IMessageHandler)ActivatorUtilities.CreateInstance(provider, real.KeyedImplementationType!),
                    handle));
        };
}
