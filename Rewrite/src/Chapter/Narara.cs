using HBRGOSakiMod.Combat;

namespace HBRGOSakiMod.Chapter;

public enum Workday { Sleep, Refusal, Payday, Work, Update, Rest }

/// <summary>One encounter, one shared pressure meter. Card counters are
/// keyed by seat and remain independent across round boundaries.</summary>
public sealed class Narara
{
    public const int OfflineFloor = 53997;
    public const int Interval = 7;
    private readonly Dictionary<ulong, int> counts = [];
    private int chunkBase;
    private decimal spent;
    private bool forced;
    public int Sleep { get; private set; } = 5;
    public int Pressure { get; private set; }
    public int Enraged { get; private set; }
    public int Layers { get; private set; } = 3;
    public int Lives { get; private set; } = 4;
    public bool LastDpTriggered { get; private set; }
    public bool EndTurn { get; private set; }
    public Workday Next { get; private set; } = Workday.Sleep;
    public decimal Rage => Enraged == 0 ? 0 : 15m * (1L << Math.Min(30, Enraged - 1)) * (Enraged > 1 ? 1.5m : 1);
    public int WorkHits(int ascension) => (ascension >= 9 ? 7 : 6) - (forced ? 2 : 0);
    public static int MoneyDamage(int gold) => Math.Max(0,gold / 2) + Math.Max(1,gold / 20);
    public static int Floor(int? requested) => requested is > 0 ? requested.Value : OfflineFloor;

    public void Initialize(int maximum) => chunkBase = Math.Max(1, maximum);
    private decimal Boundary(int life) => decimal.Floor(chunkBase * (decimal)Math.Clamp(life,0,4) / 4m);
    public decimal HealLimit(decimal maximum) => Math.Max(0, maximum - spent);
    public decimal Allowed(decimal hp, decimal loss) => EndTurn ? 0 : Math.Clamp(loss, 0, Math.Max(0, hp - Boundary(Lives-1)));
    public void Begin() => EndTurn = false;
    public int UntilGift(ulong owner) => Interval - counts.GetValueOrDefault(owner);
    public bool Manual(ulong owner)
    {
        counts[owner] = (counts.GetValueOrDefault(owner) + 1) % Interval;
        return counts[owner] == 0;
    }

    private void Wake(bool byPressure)
    {
        Sleep = Pressure = 0;
        forced = byPressure;
        if (forced) Enraged++;
        Next = forced ? Workday.Work : Workday.Refusal;
        counts.Clear();
    }

    public bool HitOnce()
    {
        if (Sleep <= 0 || ++Pressure < Interval) return false;
        Wake(true);
        return true;
    }

    public void Advance(int exhausted = 0)
    {
        switch (Next)
        {
            case Workday.Sleep:
                if (--Sleep <= 0) Wake(false);
                break;
            case Workday.Refusal: Next = Workday.Payday; break;
            case Workday.Payday: Next = Workday.Work; break;
            case Workday.Work: forced = false; Next = Workday.Update; break;
            case Workday.Update: Next = Workday.Rest; break;
            case Workday.Rest:
                if (exhausted == 0) { Next = Workday.Refusal; break; }
                Next = Workday.Sleep;
                Sleep = exhausted;
                Layers = Math.Min(3, Layers + 1);
                Pressure = 0;
                counts.Clear();
                break;
        }
    }

    public void RecoverShell() => Layers = Math.Max(Layers,1);

    public bool ObserveHp(decimal current, decimal maximum, bool playerTurn)
    {
        if (Lives <= 1 || current > Boundary(Lives-1) || current <= 0) return false;
        Lives--;
        spent = Math.Max(0, maximum - current);
        EndTurn |= playerTurn;
        return playerTurn;
    }

    // A single strike may erode the next shell down to one, but never
    // destroy a second layer. HP overflow is discarded on each threshold.
    public HitResult Settle(Combatant before, HitResult original, int contest, bool playerTurn)
    {
        if (contest < 0 || EndTurn) return new(before, 0, 0, 0, 0);
        bool direct = before.Dp > 0 && original.HpDamage > 0 && original.DpDamage == 0;
        decimal ratio = (contest > 0 ? 1.5m : 1m) * (before.Dp > 0 ? .75m : 1) * (100 / (100 + Rage));
        decimal size = decimal.Floor(original.Damage * ratio);
        decimal block = original.BlockSpent > 0 ? Math.Min(before.Block, size) : 0;
        decimal incoming = Math.Max(0, size - block);
        if (before.Dp > 0 && !direct && incoming > 0)
        {
            if (Layers < 1) RecoverShell();
            decimal drained = Math.Min(incoming, before.Dp);
            decimal afterDp = before.Dp - drained;
            if (afterDp <= 0)
            {
                Layers--;
                if (Layers > 0)
                {
                    afterDp = Math.Max(1, before.MaxDp - (incoming - drained));
                    drained += before.MaxDp - afterDp;
                }
                else
                {
                    if (Sleep > 0) Wake(false);
                    if (playerTurn && !LastDpTriggered) EndTurn = LastDpTriggered = true;
                }
            }
            var state = Layers > 0 ? before : before.TakeHit(new Hit(before.Dp) { Route = HitRoute.DpOnly }).After;
            return new(state.WithResources(before.Hp, afterDp, before.Block - block), size, block, drained, 0);
        }
        decimal hp = original.HpDamage > 0 ? Allowed(before.Hp, incoming) : 0;
        return new(original.After.WithResources(before.Hp - hp, before.Dp, before.Block - block), size, block, 0, hp);
    }
}
