using System.Text;

namespace HBRGOSakiMod.Presentation;

public readonly record struct PhotoBounds(int X, int Y, int Width, int Height)
{
    public const int CardWidth = 512, CardHeight = 384;
    public PhotoBounds Fit()
    {
        if (Width < 1 || Height < 1) return default;
        double scale = .88 * Math.Min((double)CardWidth / Width, (double)CardHeight / Height);
        int w = Math.Max(1, (int)Math.Round(Width * scale)), h = Math.Max(1,(int)Math.Round(Height * scale));
        return new((CardWidth - w) / 2, (CardHeight - h) / 2, w, h);
    }

    public static PhotoBounds Subject(ReadOnlySpan<byte> pixels, int w, int h)
    {
        if (w <= 0 || h <= 0 || pixels.Length != 4L * w * h) return default;
        int x = w, y = h, end = 0, bottom = 0;
        for (int row = 0; row < h; row++)
        for (int col = 0; col < w; col++)
        {
            if (pixels[(row * w + col) * 4 + 3] <= 16) continue;
            x = Math.Min(x, col);
            y = Math.Min(y, row);
            end = Math.Max(end, col + 1);
            bottom = row + 1;
        }
        return bottom == 0 ? default : new(x, y, end - x, bottom - y);
    }

    public static string? FixedArt(string monster) => monster switch
    {
        "FlatHand" => "res://images/monsters/hbrgo_act4/flat_hand_phase12.png",
        "SkullFeather" => "res://images/map/boss_nodes/skull_feather.png",
        "DeathSlug" => "res://images/map/boss_nodes/death_slug.png",
        "Rocket" => "res://images/packed/card_portraits/phantoms/rocket.png",
        "Crusher" => "res://images/packed/card_portraits/phantoms/crusher.png",
        _ => null
    };
}

public enum FrameStyle { Saki31O, Saki30A, Hotaru, Garden, Phantom }
public static class CardFrame
{
    private const string Base = "res://images/ui/hbr_card_style/";
    public const string Halo = Base + "phantom_glow.png";
    public static string Path(FrameStyle family, string rarity)
    {
        string set = family switch
        {
            FrameStyle.Saki30A or FrameStyle.Phantom => "30a", FrameStyle.Hotaru => "hotaru",
            FrameStyle.Garden => "memory", _ => "31o"
        };
        var rank = rarity switch { "Uncommon" => "uncommon", "Rare" => "rare", _ => "common" };
        return $"{Base}frame_{set}_{rank}.png";
    }

    public static string Reveal(string key, string title, int level, int max, int previous = -1,
        double seconds = double.PositiveInfinity)
    {
        var runes = title.EnumerateRunes().ToArray();
        int[] order = Enumerable.Range(0, runes.Length).Where(i =>
            !Rune.IsWhiteSpace(runes[i]) && !Rune.IsPunctuation(runes[i])).ToArray();
        uint seed = 2166136261;
        foreach (char ch in key) seed = unchecked((seed ^ ch) * 16777619);
        for (int i = order.Length - 1; i > 0; i--)
        {
            seed += 0x6d2b79f5;
            uint value = seed;
            value = (value ^ (value >> 15)) * (value | 1);
            value ^= value + ((value ^ (value >> 7)) * (value | 61));
            int index = (int)(((ulong)(value ^ (value >> 14)) * (uint)(i + 1)) >> 32);
            (order[i], order[index]) = (order[index], order[i]);
        }
        int Shown(int degree) => degree < 0 || order.Length == 0 ? 0 :
            Math.Clamp((degree + 1) * order.Length / (Math.Max(0, max) + 1), 1, order.Length);
        int known = Shown(level), before = Shown(previous);
        for (int rank = 0; rank < order.Length; rank++)
        {
            double offset = seconds - .25 - .14 * (rank - before);
            if (rank < known && (rank < before || offset >= .52)) continue;
            int i = order[rank];
            int step = rank < known && offset >= 0 ? (int)(seconds / .045) : 0;
            string glyphs = runes[i].Value < 11904 ? "±¶¤¦øª©¾µ¥ÐÆ" : "惘銘銑鋒鍍涌鎬綾璇錦縷璨鐸燦灼鋭鍛錯";
            runes[i] = new Rune(glyphs[(int)((seed + (uint)(i * 13 + step * 7)) % glyphs.Length)]);
        }
        return string.Concat(runes.Select(r => r.ToString()));
    }
}
