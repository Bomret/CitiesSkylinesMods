using System.Text.Json;

namespace WorkshopUpload;

/// <summary>A Workshop item as the public Steam Web API reports it.</summary>
internal sealed record WorkshopItemDetails(long TimeUpdated, string Description);

/// <summary>Reads a Workshop item through the public, keyless <c>GetPublishedFileDetails</c> call.</summary>
internal static class SteamWebApi
{
    private static readonly Uri DetailsUri =
        new("https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/");

    public static async Task<WorkshopItemDetails> GetDetailsAsync(HttpClient http, string itemId)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["itemcount"] = "1",
            ["publishedfileids[0]"] = itemId,
        });
        using var response = await http.PostAsync(DetailsUri, form).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        return ParseDetails(json, itemId);
    }

    private static WorkshopItemDetails ParseDetails(string json, string itemId)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("response", out var response)
            || !response.TryGetProperty("publishedfiledetails", out var items)
            || items.ValueKind != JsonValueKind.Array
            || items.GetArrayLength() == 0)
        {
            throw new RefusalException($"the Steam Web API returned no details for item {itemId}");
        }

        var item = items[0];
        var unreadable = $"the Steam Web API reports item {itemId} as unreadable";
        if (!item.TryGetProperty("result", out var result) || !result.TryGetInt32(out var resultCode) || resultCode != 1)
        {
            throw new RefusalException(unreadable);
        }

        if (!item.TryGetProperty("time_updated", out var timeUpdated) || !timeUpdated.TryGetInt64(out var timeUpdatedSeconds)
            || !item.TryGetProperty("description", out var description))
        {
            throw new RefusalException(unreadable);
        }

        return new WorkshopItemDetails(timeUpdatedSeconds, description.GetString() ?? string.Empty);
    }

    /// <summary>
    /// Compares the live description with the expected text, ignoring line-ending and trailing-whitespace
    /// differences. Returns <see langword="null"/> when they match, or one line naming the first difference.
    /// </summary>
    public static string? FindDescriptionDifference(string live, string expected)
    {
        var liveLines = Normalize(live);
        var expectedLines = Normalize(expected);
        for (var i = 0; i < Math.Min(liveLines.Count, expectedLines.Count); i++)
        {
            if (liveLines[i] != expectedLines[i])
            {
                return $"line {i + 1} reads \"{Excerpt(liveLines[i])}\" instead of \"{Excerpt(expectedLines[i])}\"";
            }
        }

        return liveLines.Count == expectedLines.Count
            ? null
            : $"it has {liveLines.Count} lines instead of {expectedLines.Count}";
    }

    private static List<string> Normalize(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(line => line.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static string Excerpt(string line) => line.Length <= 60 ? line : line[..60] + "…";
}
