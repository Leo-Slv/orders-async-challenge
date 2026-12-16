using System.Text.Json;

namespace OrderFlow.Api.Json;

internal static class JsonText
{
    /// <summary>Returns null if the field is missing, is not a text or is not valid Unicode.</summary>
    public static string? Read(JsonElement field)
    {
        if (field.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return field.GetString();
        }
        catch (InvalidOperationException)
        {
            // The text is not valid Unicode, such as half of an emoji.
            return null;
        }
    }
}
