using System.Collections.Immutable;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Runs;

/// <summary>One player's battle-local resources. Both the game adapter and the
/// deterministic battle use the same rules. Neither retains a model between runs.</summary>
public sealed class Fighter
{
    private ImmutableDictionary<Card, int> powers = ImmutableDictionary<Card, int>.Empty;
    private bool tuneDual, tuneBow, danceDual, danceBow;
    private int switches, finishes, spent;
    private Form duet;

    public Fighter(int carried, int bonusCapacity = 0, ChargeReserve? reserve = null)
    {
        pool = reserve ?? new();
        BonusCapacity = Math.Clamp(bonusCapacity, 0, int.MaxValue / 2 - 7);
        Hearts = Math.Clamp(carried, 0, MaximumHearts);
    }
    public int BonusCapacity { get; }
    public int MaximumHearts => (7 + BonusCapacity) * HeartFactor;
    public Stance Stance { get; set; }
    public int Hearts { get; private set; }
    private readonly ChargeReserve pool;
    public int Charge => pool.Amount;
    public bool MagicMode { get; private set; }
    public int HeartFactor => Power(Card.SwordheartClarity) > 0 ? 2 : 1;
    public int Power(Card id) => powers.GetValueOrDefault(id);
    public int SpentHearts => spent;
    public bool CanChase => Stance.Current switch
    {
        Form.Dual => Stance.NextChases || danceDual,
        Form.Bow => Stance.NextChases && Power(Card.Unaccompanied) > 0,
        _ => false
    };
    public bool NeedsFinisher => MagicMode && Hearts == 0;

    public int SharedSwordBonus(IEnumerable<Fighter> livingAllies)
    {
        long total = 0;
        foreach (var ally in livingAllies)
            if (ally != this && ally.MagicMode) total += ally.Power(Card.MagicSwordSharing);
        return (int)Math.Min(total, int.MaxValue);
    }

    public Situation Snapshot(int energy) => new(Stance, energy)
    {
        Powers = powers, Echo = duet, Charge = Charge, MagicMode = MagicMode, Swordhearts = Hearts,
        TunedDual = tuneDual, TunedBow = tuneBow, DanceDual = danceDual, DanceBow = danceBow
    };

    public void BeginTurn()
    {
        finishes = 0;
        Stance = Stance.NewTurn();
        AddCharge(Power(Card.PerTurnCharge));
    }

    public void EndTurn()
    {
        powers = powers.Remove(Card.Polyphony).Remove(Card.Fermata).Remove(Card.Transpose);
        tuneDual = tuneBow = danceDual = danceBow = false;
        duet = Form.Normal;
    }

    public bool OpenSword()
    {
        if (MagicMode || Hearts == 0) return false;
        MagicMode = true;
        spent = 0;
        return true;
    }

    // Emergency retreat discards the spent balance without a finisher or turn penalty.
    public void Retreat()
    {
        spent = 0;
        MagicMode = false;
    }

    public (int Hits, bool First)? CloseSword()
    {
        if (!MagicMode) return null;
        int hits = spent;
        Retreat();
        return (hits, finishes++ == 0);
    }

    public void AddCharge(int amount) => pool.Change(amount);

    public void GainHearts(int amount, bool scaled = false)
    {
        if (MagicMode || amount <= 0) return;
        Hearts = (int)Math.Min(MaximumHearts, Hearts + (long)amount * (scaled ? 1 : HeartFactor));
    }

    public void SpendHearts(int amount)
    {
        amount = Math.Clamp(amount, 0, Hearts);
        Hearts -= amount;
        if (MagicMode) spent += amount;
    }

    public bool SwitchGivesStrength() => Power(Card.Swift) > 0 && ++switches % 2 == 0;
    public void ConsumeCadenza() => powers = powers.Remove(Card.Cadenza);

    public Form TakeEcho()
    {
        Form copy = duet;
        duet = Form.Normal;
        return copy;
    }
    public void ClearTuning() => tuneDual = tuneBow = false;

    public void Apply(Status status)
    {
        switch (status.Source)
        {
            case Card.Tuning:
                if (status.Face == Form.Bow) tuneBow = true;
                else tuneDual = true;
                return;
            case Card.BladeDance:
                if (status.Face == Form.Bow) danceBow = true;
                else danceDual = true;
                return;
            case Card.Duet:
                if (duet != Form.Dual) duet = status.Face;
                return;
        }
        bool single = status.Source is Card.Swift or Card.SwordheartClarity or Card.MagicSwordSharing
            or Card.MagicSwordUniversality or Card.Unaccompanied or Card.DualSwordsEnhancement
            or Card.Musou or Card.Fortissimo or Card.Sostenuto or Card.Polyphony or Card.Cadenza
            or Card.Fermata or Card.Transpose;
        powers = powers.SetItem(status.Source, (single ? 0 : Power(status.Source)) + status.Amount);
    }
}
