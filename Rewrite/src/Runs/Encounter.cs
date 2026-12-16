using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Runs;

/// <summary>Deterministic single-player combat for exercising the rules without
/// a game process. The caller supplies the enemy intents, opponents and RNG.</summary>
public sealed partial class Encounter
{
    private readonly SoulDice dice;
    private readonly Func<int, int> choose;
    private readonly Fighter fighter;
    private readonly Combatant[] enemies;
    private readonly Dictionary<ActionKind, int>[] debuffs;
    private readonly int deckSize;
    private int bonusEnergy;
    public bool MagicMode => fighter.MagicMode;
    public bool TurnEnded { get; private set; }
    public bool AttackIncoming { get; set; }
    public int Energy { get; private set; }
    public int Hearts => fighter.Hearts;
    public int Charge => fighter.Charge;
    public int Strength { get; private set; }
    public int Round { get; private set; }
    public Meter Drive { get; private set; } = new(1);
    public Combatant Hero { get; private set; }
    public IReadOnlyList<Combatant> Opponents { get; }
    public DeckCycle DeckCycle { get; }
    public Stance Stance => fighter.Stance;
    public RollHistory History { get; } = new();
    public SenseRun Senses { get; private set; }
    public FateRun Fate { get; }
    public bool Over => !Hero.IsAlive || enemies.All(e => !e.IsAlive);
    public int Power(Card id) => fighter.Power(id);
    public int Layers(int index, ActionKind effect) => debuffs[index].GetValueOrDefault(effect);

    public Encounter(DeckCycle cards, Combatant hero, IEnumerable<Combatant> opponents,
        Func<int> d100, Func<int, int> randomIndex, FateRun? fate = null, SenseRun? senses = null)
    {
        Hero = hero;
        DeckCycle = cards;
        enemies = opponents.ToArray();
        Opponents = Array.AsReadOnly(enemies);
        debuffs = enemies.Select(_ => new Dictionary<ActionKind, int>()).ToArray();
        choose = randomIndex;
        deckSize = cards.DeckSize;
        Fate = fate ?? FateRun.Start();
        fighter = new(Fate.Swordheart);
        Senses = (senses ?? new SenseRun()).BeginCombat();
        dice = new(d100, new FateCombat(Fate));
        TurnEnded = true;
    }

    public void BeginTurn(int energy = 3, int draw = 5)
    {
        if (!TurnEnded || Over) throw new InvalidOperationException("No pending player turn.");
        ArgumentOutOfRangeException.ThrowIfNegative(energy);
        ArgumentOutOfRangeException.ThrowIfNegative(draw);
        if (Round > 0)
        {
            BeginEnemyPhase();
            EndEnemyPhase();
        }
        Round++;
        TurnEnded = false;
        fighter.BeginTurn();
        Hero = Hero.WithResources(Hero.Hp, Hero.Dp,
            Power(Card.Sostenuto) > 0 ? decimal.Floor(Hero.Block / 2) : 0, Hero.DpCeilingPercent);
        Energy = energy + bonusEnergy + Power(Card.Symphony);
        bonusEnergy = 0;
        if (Hearts >= 7) Energy += Power(Card.MagicSwordUniversality);
        if (MagicMode)
        {
            Energy++;
            if (Power(Card.MagicSwordSharing) > 0) draw++;
            SpendHearts(Math.Min(Hearts, HeartFactor));
            if (Hearts == 0) FinishSword();
        }
        if (!TurnEnded && !Over) DeckCycle.Draw(draw);
    }

    public void EndTurn()
    {
        if (TurnEnded) return;
        TurnEnded = true;
        WeakTurns = Math.Max(0, WeakTurns - 1);
        VulnerableTurns = Math.Max(0, VulnerableTurns - 1);
        if (MagicMode && AttackIncoming && Power(Card.SakuraRain) > 0 && Hearts >= HeartFactor)
        {
            rain = true;
            SpendHearts(HeartFactor);
            if (Hearts == 0) FinishSword();
        }
        DeckCycle.EndTurn(Stance.Current);
        fighter.EndTurn();
    }

    private int HeartFactor => fighter.HeartFactor;
    private void SpendHearts(int amount) => fighter.SpendHearts(amount);

    public bool OpenSword()
    {
        if (TurnEnded || Over || !fighter.OpenSword()) return false;
        DeckCycle.AddFeint();
        return true;
    }

    public bool FinishSword()
    {
        if (fighter.CloseSword() is not { } finish) return false;
        DeckCycle.RemoveFeint();
        int target = Array.FindIndex(enemies, unit => unit.IsAlive);
        if (target >= 0 && Hero.IsAlive)
        {
            var finisher = DeckCycle.Finisher;
            var state = Snapshot(target) with { AutomaticHits = finish.Hits, AutoPlay = true };
            var plan = Play.Plan(finisher.Id, finisher.Upgraded, state)!;
            ResolveEffects(plan, target, new(1, 1, 0, 0), false);
        }
        if (finish.First && !Over)
        {
            fighter.GainHearts(Power(Card.Chiburi));
            if (Power(Card.Musou) > 0) return true;
        }
        EndTurn();
        return true;
    }

    private Situation Snapshot(int target) => fighter.Snapshot(Energy) with
    {
        AttackIncoming = AttackIncoming, BelowHalfLife = Hero.Hp * 2 < Hero.MaxHp,
        Block = (int)Math.Min(int.MaxValue, Hero.Block), Living = enemies.Count(e => e.IsAlive),
        Broken = enemies.Count(e => e.IsAlive && e.BreakTurns > 0), TargetBroken = enemies[target].BreakTurns > 0,
        TargetVulnerableAndFragile = Layers(target, ActionKind.Vulnerable) > 0 && Layers(target, ActionKind.Fragile) > 0,
    };

    public RolledPlay? TryPlay(BattleCard card, int target = 0, Form choice = Form.Normal)
    {
        if (Over || TurnEnded || !DeckCycle.Hand.Contains(card)) return null;
        var definition = Deck.Definitions[card.Id];
        if (definition.Target != Target.AnyEnemy) target = Array.FindIndex(enemies, e => e.IsAlive);
        if ((uint)target >= enemies.Length || !enemies[target].IsAlive || !Enum.IsDefined(choice)) return null;
        var before = card.Bind(Snapshot(target) with { Chosen = choice });
        var play = Play.RollAndPlan(card.Id, card.Upgraded, before, dice, Round);
        if (play is null) return null;
        History.Record(definition.Key, play.Roll);
        fighter.ConsumeCadenza();
        Energy -= play.Plan.Payment.Energy;
        SpendHearts(play.Plan.Payment.Hearts);
        fighter.Stance = play.Plan.After;
        int beforeBreaks = Stance.Breaks;
        bool attack = definition.Kind == CardKind.Attack;
        Form echo = attack ? fighter.TakeEcho() : Form.Normal;
        ResolveEffects(play.Plan, target, play.Roll.Bonus, false);
        if (attack) fighter.ClearTuning();
        var piles = play.Plan;
        bool broke = Stance.Breaks > beforeBreaks;
        if (echo != Form.Normal && !Over && Play.Echo(card.Id, card.Upgraded, before, play) is { } second)
        {
            int afterFirst = Stance.Breaks;
            ResolveEffects(second, target, play.Roll.Bonus, echo == Form.Bow);
            // Draw and growth repeat, while the physical card moves between piles only once.
            var repeated = second.Effects.Select(e => e is ActionEffect { Kind: ActionKind.DrawIfDpBreak }
                ? new ActionEffect(ActionKind.Draw, Stance.Breaks > afterFirst ? 2 : 1) : e);
            piles = piles with { Effects = piles.Effects.AddRange(repeated) };
        }
        DeckCycle.Resolve(card, piles, play.Roll.Bonus, broke);
        if (play.Plan.Payment.Chase && Stance.Current == Form.Dual)
            Hero = Hero.GainBlock(2 * Power(Card.Accompaniment));
        Drive = Drive.Credit(Meter.CardCharge(definition.Kind));
        var payout = new SoulPayout().Add(play.Roll);
        fighter.AddCharge(payout.ChargeAfter(Charge, Power(Card.Fermata) > 0) - Charge);
        fighter.GainHearts(payout.HeartsGained(Hearts, HeartFactor == 2), scaled: true);
        Senses = payout.Credit(Senses);
        Energy += play.Roll.Bonus.Energy;
        if (play.Roll.Best.Critical)
        {
            Hero = Hero.GainBlock(Power(Card.Accent));
            DeckCycle.Draw(Power(Card.Improvisation));
        }
        for (int i = 0; i < payout.Fragments.SelfHits && Hero.IsAlive; i++)
            Hero = Hero.TakeHit(new Hit(7) { Kind = HitKind.Fixed }).After;
        for (int i = 0; i < enemies.Length; i++)
            if (enemies[i].IsAlive) AddLayers(i, ActionKind.Fragile, 2 * payout.Fragments.Bursts);
        if (!Over) DeckCycle.Draw(payout.Fragments.Draws);
        if (MagicMode && Hearts == 0) FinishSword();
        return play;
    }
}
