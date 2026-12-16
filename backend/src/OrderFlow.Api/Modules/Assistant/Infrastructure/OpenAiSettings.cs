namespace OrderFlow.Api.Modules.Assistant.Infrastructure;

/// <param name="ApiKey">Secret: never goes to logs, traces or responses.</param>
internal sealed record OpenAiSettings(string ApiKey, string Model, Uri? Endpoint)
{
    private const string DefaultModel = "gpt-5.4-mini";

    /// <summary>Returns null if there is no key, which turns the assistant off.</summary>
    public static OpenAiSettings? Read(IConfiguration configuration)
    {
        var section = configuration.GetSection("Assistant");
        var key = section["ApiKey"]?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var model = section["Model"]?.Trim();
        // Only the tests set it, to take the place of the provider.
        var endpoint = section["Endpoint"];

        return new OpenAiSettings(
            key,
            string.IsNullOrEmpty(model) ? DefaultModel : model,
            string.IsNullOrEmpty(endpoint) ? null : new Uri(endpoint));
    }

    // The generated one would show the key.
    public override string ToString() => $"{nameof(OpenAiSettings)} {{ Model = {Model} }}";
}
