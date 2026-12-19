using HBRGOSakiMod.Presentation;
using System.Runtime.CompilerServices;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public abstract class FormChoice() : CardModel(-1, CardType.Skill, CardRarity.Token, TargetType.Self,
    shouldShowInCardLibrary: false)
{
    public override string PortraitPath => CardDisplay.Portrait(Deck.Definitions[Card.ChihayaClassmate], Form.Normal);
    public override string BetaPortraitPath => PortraitPath;
    protected override bool IsPlayable => false;
}

[CustomID("REPTURE_BOW_CHOICE_HBRGO_SAKI")]
public sealed class BowChoice : FormChoice;
[CustomID("REPTURE_DUAL_SWORDS_CHOICE_HBRGO_SAKI")]
public sealed class DualChoice : FormChoice;

/// <summary>Only the manual starts or ends a binding. It owns durable run data.
/// Multiple players use the same enemy board and independent private resources.</summary>
public sealed partial class StarterHost : IThirtyOneOHost
{
    private static readonly ConditionalWeakTable<Player, StarterHost> Sessions = new();
    private readonly Player owner;
    private readonly ElectronicSoldierManual31O manual;
    private readonly EnemyBoard board;
    private readonly Fighter fighter;
    internal PlayHistory History { get; }
    private readonly ThirtyOneOBinding binding;
    private readonly Dictionary<ThirtyOneOModel, BattleCard> instances = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CardModel, int> automatic = new(ReferenceEqualityComparer.Instance);
    private Creature Self => owner.Creature;
    private bool Active => Self.IsAlive && Self.CombatState == board.Battle && owner.PlayerCombatState != null;
    private bool HasTargets => Active && board.Battle.HittableEnemies.Count > 0;
    public SenseRun Senses { get => manual.Senses; set => manual.Senses = value; }

    private StarterHost(Player player, ElectronicSoldierManual31O source, ICombatState battle)
    {
        owner = player;
        manual = source;
        board = WorldBattle.For(battle);
        var shared = SharedPlay.For(owner)!;
        History = shared.Plays;
        fighter = new(manual.Fate.Swordheart, HextechEffects.GetSwordheartMaximumBonus(owner), shared.Reserve);
        fighter.AddCharge(EquipmentContent.Charge(owner));
        binding = new(new CombatSession(owner, board, manual.Fate), this);
    }

    public static void Begin(Player owner)
    {
        if (owner.Creature.CombatState is not { } battle ||
            owner.Relics.OfType<ElectronicSoldierManual31O>().FirstOrDefault() is not { } source ||
            owner.Character is not Hero31O) return;
        if (Sessions.TryGetValue(owner, out var old))
        {
            if (old.board.Battle == battle) return;
            old.binding.Dispose();
            Sessions.Remove(owner);
        }
        Sessions.Add(owner, new(owner, source, battle));
    }

    public static void End(Player owner, bool victory, bool boss)
    {
        if (!Sessions.TryGetValue(owner, out var host)) return;
        Sessions.Remove(owner);
        host.binding.Dispose();
        host.manual.Fate = host.manual.Fate.FinishCombat(host.fighter.Hearts, victory && boss);
    }

    internal static void BrokeShell(Player source)
    {
        if (!Sessions.TryGetValue(source, out var host) || !host.Active) return;
        var previous = host.fighter.Stance;
        host.fighter.Stance = previous with { Breaks = previous.Breaks + 1 };
    }

    public static void ClearCharge(Player owner)
    {
        SharedPlay.For(owner)?.Reserve.Set(0);
    }

    public static async Task BeforeDraw(Player owner)
    {
        Begin(owner);
        if (!Sessions.TryGetValue(owner, out var host) || !host.Active) return;
        var templates = owner.PlayerCombatState!.DrawPile.Cards.OfType<ThirtyOneOModel>()
            .Where(card => card.Rule.Finisher).ToArray();
        foreach (var item in templates)
            await CardPileCmd.RemoveFromCombat(item, skipVisuals: true);
    }

    public static async Task TurnStart(Player owner, PlayerChoiceContext choices)
    {
        Begin(owner);
        if (!Sessions.TryGetValue(owner, out var host) || !host.Active) return;
        Fighter state = host.fighter;
        host.rain = false;
        host.redirect = false;
        state.BeginTurn();
        int extra = state.Power(Card.Symphony) + (state.Hearts >= 7 ? state.Power(Card.MagicSwordUniversality) : 0);
        if (state.MagicMode) extra++;
        if (extra > 0) await PlayerCmd.GainEnergy(extra, owner);
        if (!state.MagicMode || !host.Active) return;
        state.SpendHearts(state.HeartFactor);
        if (state.NeedsFinisher) await host.Finish(choices);
    }

    public static async Task TurnEnd(Player owner, PlayerChoiceContext choices)
    {
        if (!Sessions.TryGetValue(owner, out var host) || !host.Active) return;
        var state = host.fighter;
        foreach (var item in owner.PlayerCombatState!.Hand.Cards.OfType<ThirtyOneOModel>())
        {
            if (item.Rule.Id != Card.Ritardando) continue;
            var growth = host.Track(item);
            if (state.Stance.Current == Form.Dual) growth.DualGrowth += 2;
            if (state.Stance.Current == Form.Bow) growth.BowGrowth += 4;
        }
        if (state.MagicMode && state.Power(Card.SakuraRain) > 0 && state.Hearts >= state.HeartFactor &&
            host.board.Battle.HittableEnemies.Any(c => c.Monster?.NextMove?.Intents.Any(i =>
                i.IntentType is IntentType.Attack or IntentType.DeathBlow) == true))
        {
            state.SpendHearts(state.HeartFactor);
            host.rain = true;
            if (state.NeedsFinisher) await host.Finish(choices, ending: true);
        }
        state.EndTurn();
        if (owner.GetRelic<DeflectorProtection>() == null) host.board.TickRound();
    }

    private BattleCard Track(ThirtyOneOModel card)
    {
        if (!instances.TryGetValue(card, out var stored))
            instances.Add(card, stored = new(card.Rule.Id, card.IsUpgraded));
        return stored;
    }

    public IReadOnlyList<RollModifier> Modifiers(CardPlay play)
    {
        int garden = GardenContent.RollBonus(owner);
        IEnumerable<Fighter> LivingAllies()
        {
            foreach (var player in board.Battle.Players)
                if (player.Creature.Side == Self.Side && Sessions.TryGetValue(player, out var other)
                    && other.Active && other.board == board) yield return other.fighter;
        }
        int sharing = fighter.SharedSwordBonus(LivingAllies());
        var modifiers = new List<RollModifier>(2);
        modifiers.AddRange(EquipmentContent.Roll(owner,play.Card.Type));
        if (garden != 0) modifiers.Add(new("MemoryGarden", garden));
        if (sharing > 0) modifiers.Add(new("MagicSwordSharing", sharing));
        return modifiers;
    }

    public Situation Read(ThirtyOneOModel card)
    {
        var view = fighter.Snapshot(owner.PlayerCombatState?.Energy ?? 0);
        if (instances.TryGetValue(card, out var item)) view = item.Bind(view);
        return RewardCatalog.Augment(owner, card, view with
        {
            AutomaticHits = automatic.GetValueOrDefault(card, -1), IsCopy = card.IsDupe
        });
    }

    public async ValueTask<Situation> Prepare(PlayerChoiceContext choices, CardPlay play)
    {
        var card = (ThirtyOneOModel)play.Card;
        var view = Read(card);
        var id = card.Rule.Id;
        bool choose = id is Card.ChihayaClassmate or Card.GuardStance or Card.ChangeHands;
        bool swap = id is Card.QuickSwitch or Card.Breath or Card.Transpose ||
            id == Card.FingerRoll && ((view.CopiedX ?? play.Resources.EnergyValue) > 0 || card.IsUpgraded);
        if (choose || swap && view.Stance.Current == Form.Normal)
        {
            CardModel[] forms = [board.Battle.CreateCard<BowChoice>(owner), board.Battle.CreateCard<DualChoice>(owner)];
            var selected = await CardSelectCmd.FromChooseACardScreen(choices, forms, owner, canSkip: false);
            view = view with { Chosen = selected switch { BowChoice => Form.Bow, DualChoice => Form.Dual, _ => Form.Normal } };
        }
        if (play.Target is { IsEnemy: true } target)
            view = view with { TargetVulnerableAndFragile = target.HasPower<VulnerablePower>() && FragilePower.Count(target) > 0 };
        return view;
    }

    private void Credit(decimal amount) => DriveHost.Credit(owner, amount);

    public void Record(CardPlay play, ResolvedCard result)
    {
        var spec = ((ThirtyOneOModel)play.Card).Rule;
        if (result.Play.Roll != RollResult.Disabled)
        {
            History.Add(new(board.Battle.RoundNumber, spec.Key, result.Play.Roll, result.Totals));
            owner.GetRelic<SoulOfAnchor>()?.Record(spec.Key, result.Play.Roll);
        }
        // Each confirmed break was credited at impact, including other cards triggered mid-play.
        fighter.Stance = result.After with { Breaks = fighter.Stance.Breaks };
        if (spec.Id != Card.Cadenza) fighter.ConsumeCadenza();
        if (spec.Kind == CardKind.Attack)
        {
            fighter.TakeEcho();
            fighter.ClearTuning();
        }
        int hits = result.Play.Plan.Effects.OfType<Attack>().Sum(a => a.Hits);
        Credit(result.SettledDamage * EquipmentContent.Stats(owner).Drive(hits) + Meter.CardCharge(spec.Kind));
    }

    public async ValueTask AfterPlay(PlayerChoiceContext choices, CardPlay play, ResolvedCard result)
    {
        if (!Active) return;
        int block = 0;
        if (result.Play.Roll.Best.Critical)
        {
            block += fighter.Power(Card.Accent);
            int draw = fighter.Power(Card.Improvisation);
            if (draw > 0) await CardPileCmd.Draw(choices, draw, owner);
        }
        if (result.Play.Plan.Payment.Chase && fighter.Stance.Current == Form.Dual)
            block += 2 * fighter.Power(Card.Accompaniment);
        if (fighter.Stance.Current == Form.Bow)
            block += result.DpBreaks * 8 * fighter.Power(Card.Accompaniment);
        if (block > 0 && Active) await CreatureCmd.GainBlock(Self, block, ValueProp.Move, play);
        if (fighter.NeedsFinisher && Active) await Finish(choices);
    }
}
