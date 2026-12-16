namespace HBRGOSakiMod.ThirtyA;

public sealed record Training(int Target, int[] Materials, bool Devour, int[] Discard)
{
    public bool Valid => Target > 0 && Materials is { Length: >0 and <=1024 } && !Materials.Contains(Target)
        && Materials.All(m => m > 0) && Materials.Distinct().Count() == Materials.Length
        && Discard is { Length: <=127 } && Discard.Distinct().Count() == Discard.Length;

    public static bool Trained(PhantomEntry e) => e.Effects.Count > 0 || e.Level > 1 || e.ExtraAttack > 0 ||
        e.ExtraDefense > 0 || e.ExtraHealth > 0 || e.ExtraRoll > 0;

    // Both peers derive the candidate from their own roster. No experience,
    // levels or inherited percentages are trusted from the network message.
    public PhantomEntry? Preview(PhantomEntry[] list, Func<string, string> name, bool ticket,
        bool fullAvailable, out bool spent)
    {
        spent = false;
        if (!Valid || list.FirstOrDefault(e => e.Serial == Target) is not { } next) return null;
        long value = 0;
        foreach (int serial in Materials)
        {
            var donor = list.FirstOrDefault(e => e.Serial == serial);
            if (donor == null) return null;
            value += donor.Value;
            if (Devour) continue;
            bool full = fullAvailable && !spent && Trained(donor);
            next = next.Fuse(donor, name(donor.Monster), full);
            spent |= full;
        }
        return next.Gain(PhantomEntry.Reward(value * (Devour ? 2 : 1), ticket));
    }

    public PhantomEntry[]? Apply(PhantomEntry[] list, Func<string,string> name, bool ticket,
        bool fullAvailable, out bool spent)
    {
        var next = Preview(list, name, ticket, fullAvailable, out spent);
        if (next == null || Discard.Length != Math.Max(0, next.Effects.Count - next.Slots) ||
            !Discard.All(next.Effects.ContainsKey)) return null;
        var replacement = next with { Effects = next.Effects.RemoveRange(Discard) };
        return list.Where(e => !Materials.Contains(e.Serial))
            .Select(e => e.Serial == Target ? replacement : e).ToArray();
    }
}
