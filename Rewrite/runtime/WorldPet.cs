using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

public sealed partial class RedCrimson
{
    private static readonly string[][] Loops =
    [
        ["STRIKE"],
        ["DELTA_SCRAPE", "STRIKE"],
        ["DELTA_SCRAPE", "DISAPPEAR_RAY", "STRIKE"],
        ["BLOOD_FALL", "DELTA_SCRAPE", "DISAPPEAR_RAY", "STRIKE"],
        ["BLOOD_FALL", "DELTA_SCRAPE", "DISAPPEAR_RAY", "DESPAIRING_STARLIGHT", "STRIKE"],
        ["WORLDS_END_SUPER_NOVA", "STUN", "BLOOD_FALL", "DELTA_SCRAPE", "DISAPPEAR_RAY", "DESPAIRING_STARLIGHT", "STRIKE"]
    ];
    private int level = 1;
    [SavedProperty] public int Level { get => level; internal set => level = Math.Clamp(value, 1, 6); }
    [SavedProperty] public int ActionGauge { get; private set; }
    [SavedProperty] public int IntentCycleBonus { get; private set; }
    private int cursor;
    private bool paidDeathCost;
    internal void RaiseLevel()
    {
        if (IntentCycleBonus > 0 || Controlled || !Creature.IsAlive || Creature.CombatState is not { } battle) return;
        IntentCycleBonus = 1;
        cursor = 0;
        Creature.PrepareForNextTurn(battle.HittableEnemies);
    }
    private bool acting;
    public override bool ShouldShowInCompendium => false;
    public override int MinInitialHp => Level switch { 2 => 20, 3 => 25, 4 => 35, 5 => 50, 6 => 70, _ => 10 };
    public override int MaxInitialHp => MinInitialHp;
    internal string NextSkill()
    {
        var route = Loops[Math.Clamp(Level + IntentCycleBonus - 1, 0, Loops.Length - 1)];
        return route[cursor++ % route.Length];
    }
    private int BaseDamage => Math.Max(1, (Creature?.MaxHp ?? MinInitialHp) / 10);
    internal int Power(string move) => move switch
    {
        "WORLDS_END_SUPER_NOVA" => MinInitialHp / 5,
        "DESPAIRING_STARLIGHT" => MinInitialHp / 10,
        _ => BaseDamage
    };
    internal static int Strikes(string name) => name switch
    {
        "DESPAIRING_STARLIGHT" => 10, "WORLDS_END_SUPER_NOVA" => 5, _ => 1
    };

    internal async Task PerformSkill(string name)
    {
        if (name == "STUN" || Creature.PetOwner is not { } player || Creature.CombatState is not { } battle ||
            SharedPlay.For(player) is not { } state) return;
        var initial = battle.HittableEnemies.ToArray();
        if (initial.Length == 0) return;
        var rng = battle.RunState.Rng.CombatTargets;
        // Strike and Delta Scrape share their original target with every bonus hit.
        Creature? locked = name is "STRIKE" or "DELTA_SCRAPE" ? rng.NextItem(initial) : null;
        int count = Strikes(name) + state.CounterBonus;
        bool waived = state.CounterBonus > 0;
        state.CounterBonus = 0;
        var context = new ThrowingPlayerChoiceContext();
        await CreatureCmd.TriggerAnim(Creature, "Attack", .25f);
        for (int i = 0; i < count && Creature.IsAlive; i++)
        {
            if (locked != null)
            {
                if (!locked.IsHittable) break;
                await WorldBattle.Hit(context, player, null, locked, new Hit(BaseDamage));
                continue;
            }
            var live = battle.HittableEnemies.ToArray();
            if (live.Length == 0) break;
            if (name == "DESPAIRING_STARLIGHT")
            {
                if (rng.NextItem(live) is { } target)
                    await WorldBattle.Hit(context, player, null, target, new Hit(BaseDamage));
                continue;
            }
            int damage = name == "WORLDS_END_SUPER_NOVA" ? 2 * BaseDamage : BaseDamage;
            foreach (var target in live)
                if (target.IsHittable) await WorldBattle.Hit(context, player, null, target, new Hit(damage));
        }
        if (name == "DELTA_SCRAPE" && locked is { IsAlive: true })
            await PowerCmd.Apply<WeakPower>(context, locked, 2, Creature, null);
        if (name == "BLOOD_FALL")
            foreach (var unit in initial.Where(t => t.IsAlive))
                await PowerCmd.Apply<VulnerablePower>(context, unit, 3, Creature, null);
        if (!waived)
            player.GetRelic<RestorationMoment>()?.Adjust(name switch
            {
                "STRIKE" => 0, "BLOOD_FALL" => -4, "DELTA_SCRAPE" or "DISAPPEAR_RAY" => -2, _ => -6
            });
    }

    internal async Task Assist()
    {
        if (acting || !Creature.IsAlive || Creature.CombatState is not { } board || !board.IsLiveCombat() ||
            CombatManager.Instance.IsOverOrEnding) return;
        acting = true;
        try
        {
            if (Creature.GetCreatureNode() is { } avatar) await avatar.PerformIntent();
            await PerformMove();
            if (Creature.IsAlive && board.IsLiveCombat() && !CombatManager.Instance.IsOverOrEnding)
                Creature.PrepareForNextTurn(board.HittableEnemies);
        }
        finally { acting = false; }
    }

    private bool Controlled => Creature.PetOwner is { } owner && ThirtyABridge.Phantom(owner) == Creature;

    public override Task BeforeSideTurnStart(PlayerChoiceContext context, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!Controlled && side == Creature.Side && Creature.IsAlive && combatState.IsLiveCombat())
            Creature.PetOwner?.GetRelic<RestorationMoment>()?.Adjust(-4);
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants) =>
        !Controlled && side == Creature.Side && CombatManager.Instance.PlayersTakingExtraTurn.Count == 0 ? Assist() : Task.CompletedTask;

    public override async Task AfterCardPlayed(PlayerChoiceContext context, CardPlay play)
    {
        if (Controlled || Creature.PetOwner is not { } owner || play.Card.Owner != owner || !Creature.IsAlive ||
            Creature.CombatState is not { } battle || !battle.IsLiveCombat() || CombatManager.Instance.IsOverOrEnding ||
            StarterHost.CurrentMode(owner) != Requirement.Scythe ||
            battle.Allies.FirstOrDefault(a => a.PetOwner == owner && a.IsAlive && a.Monster is RedCrimson) != Creature) return;
        ActionGauge = Math.Min(7, ActionGauge + 1);
        if (ActionGauge < 7) return;
        try { await Assist(); }
        finally { ActionGauge = 0; }
    }

#if STS2_0115
    public override Task AfterDeath(PlayerChoiceContext context, Creature creature, MegaCrit.Sts2.Core.Models.CardModel? cause, bool prevented, float seconds)
#else
    public override Task AfterDeath(PlayerChoiceContext context, Creature creature, bool prevented, float seconds)
#endif
    {
        if (creature == Creature && !prevented && !paidDeathCost && !Controlled)
        {
            paidDeathCost = true;
            creature.PetOwner?.GetRelic<RestorationMoment>()?.Adjust(-20);
        }
        return Task.CompletedTask;
    }
}
