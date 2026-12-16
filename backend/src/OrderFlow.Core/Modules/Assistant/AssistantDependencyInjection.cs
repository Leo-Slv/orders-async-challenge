using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderFlow.Core.Modules.Assistant.Application;

namespace OrderFlow.Core.Modules.Assistant;

public static class AssistantDependencyInjection
{
    /// <summary>The executable registers the language model. Without one, the assistant is turned off.</summary>
    public static IServiceCollection AddAssistantModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new AssistantSettings(Timeout: TimeSpan.FromSeconds(20)));
        services.AddScoped<AskQuestionUseCase>();

        return services;
    }
}
