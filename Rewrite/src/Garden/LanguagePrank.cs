using System.Text;

namespace HBRGOSakiMod.Garden;

public sealed record LanguagePrank(Dictionary<string, string[]> Entries)
{
    public static bool Active(int members, int permille, Func<int, int> draw) =>
        members > 0 && permille > 0 && (permille >= 1000 || draw(1000) < permille);

    // Replace visible Han characters only. Keep BBCode, image resources,
    // format placeholders and numbers intact, even in mixed-language labels.
    public string Render(string input, ulong surface, int seed)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var result = new StringBuilder(input.Length);
        bool join = false;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            int end = c switch
            {
                '[' when input.AsSpan(i).StartsWith("[img", StringComparison.OrdinalIgnoreCase) =>
                    input.IndexOf("[/img]", i, StringComparison.OrdinalIgnoreCase) is int stop && stop >= 0 ? stop + 5 : -1,
                '[' => input.IndexOf(']', i), '{' => input.IndexOf('}', i), '<' => input.IndexOf('>', i), _ => -1
            };
            if (end > i)
            {
                result.Append(input, i, end - i + 1);
                i = end;
                join = false;
                continue;
            }
            if (c is >= '\u3400' and <= '\u9fff' && Entries.TryGetValue(c.ToString(), out var translations) &&
                translations.Length > 0)
            {
                uint random = unchecked((uint)HashCode.Combine(seed, surface, i, c));
                string term = translations[random % translations.Length];
                if (join) result.Append(' ');
                result.Append(string.IsNullOrEmpty(term) ? c.ToString() : term);
                join = true;
            }
            else { result.Append(c); join = false; }
        }
        return result.ToString();
    }
}
