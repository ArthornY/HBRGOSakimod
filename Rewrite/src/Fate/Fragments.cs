using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;

namespace HBRGOSakiMod.Fate;

public enum Fragment
{
    WideEdge, LastStand, Floor, FirstMove, Reroll, SevenSeal, Mirror, RoundNumber,
    WildDie, AllIn, LuckyNumbers, HawkEye, SwordSong, Acceleration, ProtagonistPrivilege
}

public enum Rarity { Common, Uncommon, Rare }
public enum Family { Range, Stability, SpecialNumber, Gamble, Style }

public sealed record FragmentInfo(Fragment Id, string Name, Rarity Rarity, Family Family, string Effect)
{
    public string Key { get; } = JsonNamingPolicy.SnakeCaseUpper.ConvertName(Id.ToString());
    public int Price => 80 + 40 * (int)Rarity;
    public (string Label, string Color) Badge => Family switch
    {
        Family.Range => ("区间", "E8C35A"),
        Family.Stability => ("稳定", "7799CC"),
        Family.SpecialNumber => ("特殊点数", "A77BD9"),
        Family.Gamble => ("赌一把", "D9534F"),
        _ => ("流派", "C8CDD6")
    };
}

public static class Fragments
{
    // Release order matters. The room seed indexes this sequence, including sold fragments.
    public static ImmutableArray<FragmentInfo> Catalog { get; } =
    [
        new(Fragment.WideEdge, "宽刃", Rarity.Common, Family.Range, "大成功门槛降低 2 点。"),
        new(Fragment.LastStand, "绝境", Rarity.Uncommon, Family.Range, "生命不足一半时，大成功门槛降低 5 点。"),
        new(Fragment.Floor, "托底", Rarity.Common, Family.Stability, "原始出目至少为 20。"),
        new(Fragment.FirstMove, "先手", Rarity.Rare, Family.Stability, "每回合首次掷骰时加投 1 枚优势骰。"),
        new(Fragment.Reroll, "再来", Rarity.Common, Family.Stability, "每战首次掷出 10 或更低的点数时自动重掷。"),
        new(Fragment.SevenSeal, "七之刻印", Rarity.Rare, Family.SpecialNumber, "出目含 7 时获得 1 层剑心，7 的倍数改为 2 层。"),
        new(Fragment.Mirror, "镜面", Rarity.Rare, Family.SpecialNumber, "掷出 11 至 99 的相同两位数时，伤害和格挡翻倍。"),
        new(Fragment.RoundNumber, "整数", Rarity.Common, Family.SpecialNumber, "掷出 10 的倍数时抽 1 张牌。"),
        new(Fragment.WildDie, "狂骰", Rarity.Uncommon, Family.Gamble, "大成功门槛降低 5 点。掷出 10 或以下时自身受到 7 点伤害。"),
        new(Fragment.AllIn, "孤注", Rarity.Rare, Family.Gamble, "出目修正 +15%，禁用优势骰。"),
        new(Fragment.LuckyNumbers, "幸运数字", Rarity.Uncommon, Family.Style, "双剑形态掷出 7 或 77 时必定大成功。"),
        new(Fragment.HawkEye, "鹰眼", Rarity.Uncommon, Family.Style, "弓形态大成功时，对所有敌人施加 2 层脆弱。"),
        new(Fragment.SwordSong, "剑鸣", Rarity.Uncommon, Family.Style, "大成功额外获得 2 层剑心。"),
        new(Fragment.Acceleration, "加速", Rarity.Uncommon, Family.Stability, "出目修正 +20%。"),
        new(Fragment.ProtagonistPrivilege, "主人公特典", Rarity.Rare, Family.Stability, "出目修正 -10%，加投 1 枚优势骰。")
    ];

    private static readonly FrozenDictionary<string, Fragment> Keys =
        Catalog.ToFrozenDictionary(entry => entry.Key, entry => entry.Id, StringComparer.Ordinal);

    public static FragmentInfo Info(this Fragment id) => Catalog[(int)id];

    public static Fragment? Parse(string? key) =>
        key is not null && Keys.TryGetValue(key, out var id) ? id : null;
}
