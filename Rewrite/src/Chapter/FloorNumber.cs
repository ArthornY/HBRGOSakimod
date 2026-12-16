using System.Globalization;
using System.Text.Json;

namespace HBRGOSakiMod.Chapter;

public static class FloorNumber
{
    public const int MaximumBytes = 1_048_576;

    public static bool ShouldFetch(bool enabled, bool singlePlayer, bool replay, int? supplied) =>
        enabled && singlePlayer && !replay && supplied is not > 0;

    // Only the two numeric fields participate in the result. Neither the
    // returned document nor the text of a post is stored in the profile.
    public static int? Read(ReadOnlySpan<byte> payload)
    {
        if (payload.Length is 0 or > MaximumBytes) return null;
        int highest = 0, total = 0;
        try
        {
            var data = new Utf8JsonReader(payload, new JsonReaderOptions { MaxDepth = 48 });
            while (data.Read())
            {
                if (data.TokenType != JsonTokenType.PropertyName) continue;
                bool floor = data.ValueTextEquals("lou"u8);
                if (!floor && !data.ValueTextEquals("vrows"u8)) continue;
                if (!data.Read()) return null;
                int parsed;
                if (data.TokenType == JsonTokenType.Number)
                {
                    if (!data.TryGetInt32(out parsed)) continue;
                }
                else if (data.TokenType != JsonTokenType.String || data.ValueSpan.Length > 10 ||
                    !int.TryParse(data.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out parsed)) continue;
                if (parsed <= 0) continue;
                if (floor) highest = Math.Max(highest, parsed);
                else total = Math.Max(total, parsed);
            }
        }
        catch (JsonException) { return null; }
        return highest > 0 ? highest : total > 1 ? total - 1 : null;
    }
}
