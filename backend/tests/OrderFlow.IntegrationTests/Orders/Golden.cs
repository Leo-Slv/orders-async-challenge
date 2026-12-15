using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace OrderFlow.IntegrationTests.Orders;

/// <summary>
/// Compares JSON with the approved file in Goldens, which is changed only by hand. Field order and the
/// text of numbers and dates count; the files are indented only to be readable.
/// </summary>
internal static class Golden
{
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static async Task MatchAsync(string json, [CallerMemberName] string name = "")
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Orders", "Goldens", $"{name}.json");
        var approved = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        Indent(json).Should().Be(approved.ReplaceLineEndings("\n").TrimEnd('\n'));
    }

    private static string Indent(string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(document.RootElement, Indented);
    }
}
