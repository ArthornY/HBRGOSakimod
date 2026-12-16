using System.Runtime.CompilerServices;
using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Saves.Runs;
using static HBRGOSakiMod.Runtime.GardenContent;

namespace HBRGOSakiMod.Runtime;

[CustomID("BOOST_UP_EXTRA_TURN_POWER")]
public sealed class BoostUpExtraTurnPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => ModelDb.Power<EnergyNextTurnPower>().IconPath;
    public string CustomBigIconPath => CustomPackedIconPath;
    public override LocString Description
    {
        get
        {
            var text = base.Description;
            text.Add("hbrgoSakiEnergyPrefix", "hbrgosaki");
            return text;
        }
    }
    public override Task AfterApplied(Creature? applier, CardModel? source)
    {
        if (Owner.Player is { } player && Amount > 0) PersonalTurns.Grant(player, Amount);
        return PowerCmd.Remove(this);
    }
}

[CustomID("BOOST_UP_FORM_DAMAGE_POWER")]
public sealed class BoostUpFormDamagePower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    public string CustomPackedIconPath => "res://images/powers/hbr_attack_up_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    [SavedProperty] public int BowPercent { get; private set; }
    [SavedProperty] public int DualSwordsPercent { get; private set; }
    [SavedProperty] public int ScythePercent { get; private set; }
    internal void Add(Requirement[] modes)
    {
        if (modes.Contains(Requirement.Bow)) BowPercent += 15;
        if (modes.Contains(Requirement.Dual)) DualSwordsPercent += 15;
        if (modes.Contains(Requirement.Scythe)) ScythePercent += 15;
    }
    internal int Active
    {
        get
        {
            if (!IsMutable || Owner?.Player is not { } player) return 0;
            var form = StarterHost.CurrentMode(player);
            if (form == Requirement.None && State(player).Current is SharedCard attack)
                form = BoostUp.FormOf(attack.Spec.Id);
            return form switch
            {
                Requirement.Bow => BowPercent, Requirement.Dual => DualSwordsPercent,
                Requirement.Scythe => ScythePercent, _ => 0
            };
        }
    }
    public override LocString Description
    {
        get
        {
            if (!IsMutable) return new("powers", Id.Entry + ".canonicalDescription");
            var text = base.Description;
            text.Add(nameof(BowPercent), BowPercent);
            text.Add(nameof(DualSwordsPercent), DualSwordsPercent);
            text.Add(nameof(ScythePercent), ScythePercent);
            text.Add("ActivePercent", Active);
            return text;
        }
    }
}

internal static partial class GardenContent
{
    internal static IEnumerable<Technique> Techniques(Player owner) =>
        owner.Deck.Cards.OfType<SharedCard>().Select(c => c.Spec.Id);
    internal static bool Favoured(Player player, SharedCard card) =>
        BoostUp.Dominant(Techniques(player)).Contains(BoostUp.FormOf(card.Spec.Id));

    internal static bool SupportTarget(Creature creature) => creature.IsAlive &&
        (creature.Player != null || creature.HasPower<PhantomPower>() || creature.HasPower<KozueSpiritPower>());
    internal sealed class Support
    {
        internal int Extra, Amplification, Guard, Starlight, Morale;
        internal bool Eye;
        internal readonly List<(int Value, int Left)> Bonuses = [];
    }
    private static readonly ConditionalWeakTable<Creature, Support> Help = new();
    internal static Support Aid(Creature recipient) => Help.GetOrCreateValue(recipient);
    internal static void Star(Creature recipient)
    {
        if (recipient.Player is { } player) State(player).TurnUp += 35;
        else Aid(recipient).Starlight += 35;
    }
    internal static void AdvanceSupport(Player player)
    {
        if (player.PlayerCombatState == null) return;
        foreach (var pet in player.PlayerCombatState.Pets)
        {
            if (!Help.TryGetValue(pet, out var help)) continue;
            if (help.Guard > 0) help.Guard--;
            help.Starlight = 0;
        }
    }
    internal static (int Percent, int Extra, int Amplification, bool Eye) TakeSupport(Creature unit)
    {
        if (!Help.TryGetValue(unit, out var power)) return default;
        int result = 0;
        for (int i = power.Bonuses.Count - 1; i >= 0; i--)
        {
            var (value, uses) = power.Bonuses[i];
            result += value;
            if (uses == 1) power.Bonuses.RemoveAt(i);
            else power.Bonuses[i] = (value, uses - 1);
        }
        int extra = power.Extra;
        power.Extra = 0;
        bool eye = power.Eye;
        power.Eye = false;
        return (result + power.Starlight + power.Morale * 5, extra, power.Amplification, eye);
    }

    internal static void SupportAttack(Creature recipient, int bonus, int uses)
    {
        if (recipient.Player is { } player) State(player).Buff(bonus, uses);
        else Aid(recipient).Bonuses.Add((bonus, uses));
    }
    internal static void SupportCombo(Creature recipient, int extra)
    {
        if (recipient.Player is { } player) State(player).Combo += extra;
        else Aid(recipient).Extra += extra;
    }

    internal static Task RepairCompanion(PlayerChoiceContext choices, Creature pet, decimal fraction) =>
        ChangeDp(choices, pet, (int)decimal.Floor(100m * fraction), null);

    internal static async Task ChangeDp(PlayerChoiceContext choices, Creature unit, int percent,
        CardModel? source, int cap = 100)
    {
        if (!unit.IsAlive) return;
        if (unit.Player is { } player)
        {
            if (percent < 0) Spend(player, -percent);
            else Recover(player, percent, cap);
        }
        else if (unit.PetOwner is { } owner && ThirtyABridge.Battle(owner) is { } battle && unit == battle.Main)
            await battle.SupportDp(choices, percent, cap);
        else if (unit.GetPower<KozueSpiritPower>() is { } spirit)
        {
            var dp = unit.GetPower<KozueSpiritShellPower>();
            int current = dp?.Amount ?? 0;
            int max = spirit.Stats.Dp;
            int delta = (int)((long)max * percent / 100);
            int amount = delta < 0 ? Math.Max(-current, delta) :
                Math.Max(0, Math.Min(delta, (int)((long)max * cap / 100) - current));
            if (dp == null && amount > 0)
                await PowerCmd.Apply<KozueSpiritShellPower>(choices, unit, amount, source?.Owner.Creature ?? unit, source);
            else if (dp != null && amount != 0)
                await PowerCmd.ModifyAmount(choices, dp, amount, source?.Owner.Creature ?? unit, source);
        }
    }
}

internal sealed partial class GardenAction
{
    private Creature[] Recipients => board.Allies.Where(SupportTarget).ToArray();
    private Creature Chosen => play.Target is { } target && Recipients.Contains(target) ? target : Self;
    private async Task Orchestra()
    {
        var chosen = Chosen;
        int bonus = card.OrchestraStrength();
        if (U(4)) await Attack(false);
        if (!Self.IsAlive) return;
        foreach (var ally in U(2) ? Recipients : [chosen])
            if (ally.IsAlive) SupportAttack(ally, Values(bonus), 2);
        if (U(3) && chosen.IsAlive) SupportCombo(chosen, 2);
        if (!U(6) || Owner.PlayerCombatState is not { } piles) return;
        var token = DriveHost.CurrentToken(Owner);
        int turn = piles.TurnNumber;
        if (await card.Select(choices, piles.Hand.Cards.OfType<GardenCard>()) is { } selection &&
            Self.IsAlive && Self.CombatState == board && token == DriveHost.CurrentToken(Owner) &&
            piles.TurnNumber == turn && selection.Pile == piles.Hand)
        {
            selection.EnergyCost.AddThisTurn(-1);
            selection.InvokeEnergyCostChanged();
        }
    }

    private async Task Boost()
    {
        int count = Owner.PlayerCombatState!.Hand.Cards.Count;
        await Apply<StrengthPower>(Self, Values(2));
        if (U(0))
        {
            if (Owner.Character is HbrgoSaki30A)
            {
                foreach (var ally in Recipients.Where(c => c.PetOwner == Owner && c.HasPower<PhantomPower>()))
                    Aid(ally).Amplification += 15;
            }
            else if (BoostUp.Dominant(Techniques(Owner)) is { Length: > 0 } forms)
            {
                var bonus = Self.GetPower<BoostUpFormDamagePower>() ??
                    await PowerCmd.Apply<BoostUpFormDamagePower>(choices, Self, 1, Self, card);
                bonus?.Add(forms);
            }
        }
        if (U(1))
        {
            await Energy();
            foreach (var ally in board.GetTeammatesOf(Self).Where(c => c.IsAlive).ToArray())
            {
                await ChangeDp(choices, ally, -10, card);
                if (ally.IsAlive) await Apply<StrengthPower>(ally, 1);
            }
        }
        state.Torque += BoostUp.Torque(count, card.Effects);
        if (U(4)) { await Energy(); await Draw(2); }
        if (U(5)) { await Apply<StrengthPower>(Self, 1); await Energy(); }
    }
}

public abstract partial class GardenCard
{
    internal int FreshStrength() => U(0) && IsMutable && Owner?.Creature is { } user &&
        (long)user.CurrentHp * 2 < user.MaxHp ? 120 : 60;

    internal int OrchestraStrength() => Effects.Orchestra(
        IsMutable && Owner != null ? GardenContent.Deck(Owner).Select(c => c.Actor) : []);
}
