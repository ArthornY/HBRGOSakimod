using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Relics;

/// <summary>Persist ordinary switches by turn and side. An OD turn has a distinct token,
/// so it never consumes the ordinary turn's first switch.</summary>
public readonly record struct SwitchCount(int Turn, int Sides)
{
    public SwitchCount Claim(int turn, bool enemy)
    {
        if (turn < 1) return this;
        int previous = Turn == turn ? Sides : 0;
        return new(turn, previous | (enemy ? 2 : 1));
    }
}

public sealed class SwitchTracker
{
    private object? extra;
    private SwitchCount spent;

    public bool TryClaim(int turn, bool enemy, object? token, ref SwitchCount normal)
    {
        if (turn <= 0) return false;
        if (token != null && !ReferenceEquals(token, extra))
        {
            extra = token;
            spent = default;
        }
        ref SwitchCount scope = ref (token == null ? ref normal : ref spent);
        var next = scope.Claim(turn, enemy);
        if (next == scope) return false;
        scope = next;
        return true;
    }
}

public static class RewardRules
{
    public static int SevenCharge(bool equipped, int raw) =>
        equipped && raw is > 0 and <= 100 && raw % 7 == 0 ? 2 : 0;

    public static int AddCharge(int current, int amount) =>
        (int)Math.Clamp((long)current + amount, 0, int.MaxValue);

    public static int LuckySevenHits(int hits, bool tassel) => hits < 0 || !tassel
        ? hits : (int)Math.Min(int.MaxValue, (long)hits + 3);

    public static bool OfferMusicStand(int turn, bool extraTurn, bool alreadyOffered) =>
        turn == 1 && !extraTurn && !alreadyOffered;

    public static bool FirstCritical(bool used, Die best) => !used && best.Critical;

    // 1.4.0.15 passes 20 to a ratio-based recovery method. Its 20x request is capped at the
    // missing DP, even though its description says 20%. Broken DP is never revived.
    public static decimal TeacupRecovery(decimal maximum, decimal remaining) =>
        remaining > 0 ? Math.Max(0, maximum - remaining) : 0;

    public static SenseRun ConvertManual(SenseRun prior)
    {
        // A starter upgrade refunds allocated points and never rolls the starting 15 twice.
        int revision = prior.Revision == int.MaxValue ? int.MaxValue : prior.Revision + 1;
        return new SenseRun(default, prior.Points, revision, true, prior.Settled, prior.Pending, prior.PendingAll)
            .Grant(prior.Levels.Sum);
    }

    public static decimal ReduceDraw(decimal count, int stacksAtStart) => Math.Max(0, count - Math.Max(0, stacksAtStart));

    public static decimal ShieldChange(int layers, decimal requested, bool self) =>
        self ? Math.Clamp(requested, -Math.Max(0, layers), 0) : 0;

    public static bool CanOfferClouds(int modifiers, int options, Func<float> chance) =>
        modifiers == 0 && options == 3 && chance() < .25f;

    /// <summary>Preserve the first occurrence's slot, replacing its contents with
    /// the latest play. Different enchantments are separate choices.</summary>
    public static T[] RecallChoices<T, TKey>(IEnumerable<T> history, Func<T, TKey> identify) where TKey : notnull
    {
        var slots = new Dictionary<TKey, int>();
        var choices = new List<T>();
        foreach (var play in history)
        {
            var key = identify(play);
            if (slots.TryGetValue(key, out int index)) choices[index] = play;
            else
            {
                slots.Add(key, choices.Count);
                choices.Add(play);
            }
        }
        return choices.ToArray();
    }
}
