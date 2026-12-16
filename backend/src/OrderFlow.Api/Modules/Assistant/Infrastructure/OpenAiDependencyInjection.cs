using OrderFlow.Core.Modules.Assistant.Application.Abstractions;

namespace OrderFlow.Api.Modules.Assistant.Infrastructure;

internal static class OpenAiDependencyInjection
{
    /// <summary>Without a key, nothing is registered and the assistant is turned off.</summary>
    public static IServiceCollection AddOpenAiLanguageModel(
        this IServiceCollection services,
        IConfiguration configuration) =>
        OpenAiSettings.Read(configuration) is { } settings
            ? services.AddSingleton<ILanguageModel>(provider =>
                new OpenAiLanguageModel(settings, provider.GetRequiredService<ILogger<OpenAiLanguageModel>>()))
            : services;
}
