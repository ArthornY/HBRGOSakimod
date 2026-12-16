using System.Collections.Immutable;

namespace HBRGOSakiMod.Cards;

public abstract record Effect;
public sealed record Attack(decimal Amount, int Hits, Target Target, decimal BreakPower,
    decimal DpFactor, decimal BowFactor, ImmutableArray<decimal> Additional,
    int HitsPerDestructionHundred = 0, bool PerOpponent = false) : Effect
{
    public bool BowVolley { get; init; }
    public int PerBreak { get; init; }
    public bool UseCharge { get; init; }
    public int CountFor(int destruction, bool broken) =>
        Hits + (broken ? Math.Max(0, destruction) / 100 * HitsPerDestructionHundred : 0);
}
public sealed record AddMeditation(bool Upgraded) : Effect;
public sealed record Enter(Form Form) : Effect;
public sealed record Status(Card Source, int Amount, Form Face = Form.Normal) : Effect;
public enum ActionKind
{
    Block, Draw, DrawForm, DrawIfDpBreak, Energy, EnergyNextTurn, Charge, Swordheart,
    Strength, Weak, Fragile, Vulnerable, ExtraInitialDestruction, LoseDp, ExtendBreak,
    DoubleDestruction, DamageUnpowered, ReturnToHand, GrowCard, UpgradeDeck, Escape,
    EnterMagicSword, OverdrivePercent, TriggerLuckySeven, Buffer, StrongestShield,
    Evade, RedirectAllies, RemoveBlock
}
public sealed record ActionEffect(ActionKind Kind, int Amount, Target Target = Target.Self) : Effect;

internal sealed partial class Resolution(Situation input, Definition spec, bool upgraded, Payment pay,
    Stance stance, ImmutableArray<Effect>.Builder effects)
{
    public Stance Position { get; private set; } = stance;
    private int X => (input.CopiedX ?? pay.Energy) + (upgraded ? 1 : 0);
    private int Value(int basic, int improved) => upgraded ? improved : basic;
    private void Do(ActionKind kind, int amount = 1, Target to = Target.Self)
    {
        if (amount != 0) effects.Add(new ActionEffect(kind, amount, to));
    }
    private void Buff(int amount = 1, Form face = Form.Normal) => effects.Add(new Status(spec.Id, amount, face));
    private void Draw(int count) => Do(ActionKind.Draw, count);
    private void Block(int amount) => Do(ActionKind.Block, amount);
    private void Change(Form next)
    {
        if (Position.Current == next) return;
        Position = Position.Enter(next);
        effects.Add(new Enter(next));
    }

    private void Swap()
    {
        Change(Position.Current switch { Form.Dual => Form.Bow, Form.Bow => Form.Dual, _ => input.Chosen });
    }

    private int Bonus(Form face = Form.Normal) => CardScaling.Bonus(spec.Id, face, upgraded, input, Position);

    private void Hit(decimal amount, int times = 1, int power = 1, int dp = 1, Target target = Target.AnyEnemy,
        bool fixedTarget = false, int scaling = 0, bool perEnemy = false, bool bowVolley = false, int perBreak = 0)
    {
        if (times < 1 || amount <= 0) return;
        bool bow = Position.Current == Form.Bow;
        bool canon = input.Has(Card.DualSwordsEnhancement);
        bool boosted = bow && (target == Target.AllEnemies || input.Living == 1);
        if (perEnemy || (bow && !fixedTarget) || (Position.Current == Form.Dual && input.Has(Card.Unaccompanied)))
            target = Target.AllEnemies;
        if (bow && spec.UsesForm) power++;
        if (input.TunedBow) power += 3;
        var extra = ImmutableArray.CreateBuilder<decimal>();
        if (pay.Chase) extra.Add(canon && !bow ? 1m : .5m);
        if (input.DanceBow) extra.Add(.5m);
        if (input.TunedDual) extra.Add(1m);
        effects.Add(new Attack(amount, times, target, power, dp, boosted ? (canon ? 1.5m : 1.25m) : 1m,
            extra.ToImmutable(), scaling, perEnemy)
            { BowVolley = bowVolley, PerBreak = perBreak, UseCharge = spec.Id == Card.ChargeBurst });
    }
}
