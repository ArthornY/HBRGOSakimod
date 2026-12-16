using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Relics;

/// <summary>The shield uses an independent D100 stream for each hit. Include stable model IDs,
/// not process-specific string hashes, to keep all peers on the same die.</summary>
public readonly record struct ShieldCheck(uint Run, int Seat, uint Action, int History, int Round, int Side,
    uint Defender, uint Attacker, string Body, string Foe, string Source, decimal Amount, int Properties)
{
    private static uint Combine(uint value, uint next) => unchecked(value * 397U ^ next);
    private static uint Identity(string key) => key.Aggregate(352654597U, (value, c) => Combine(value, c));

    public uint Seed(int die)
    {
        ReadOnlySpan<uint> components = [(uint)Seat, Action, (uint)History, (uint)Round, (uint)Side,
            Defender, Attacker, Identity(Body), Identity(Foe), Identity(Source),
            (uint)Math.Clamp(Amount * 100, 0, int.MaxValue), (uint)Properties, (uint)die];
        uint state = Run;
        foreach (uint component in components) state = Combine(state, component);
        return state;
    }

    public RollResult Resolve(Func<uint, int> sample, FateCombat fate, int charge, bool lowLife, bool guide)
    {
        int index = 0;
        var snapshot = this;
        // Only the advantage die and the critical range affect this roll. It cannot
        // consume the next ordinary play's reroll, extra die or energy budget.
        var dice = new SoulDice(() => sample(snapshot.Seed(index++)));
        return dice.Roll(new(CardKind.Other)
        {
            Use = RollUse.AdvantageOnly,
            AddedRange = fate.CriticalRange(lowLife),
            Charge = charge,
            Advantage = guide && !fate.BlocksAdvantage ? 1 : 0
        });
    }
}
