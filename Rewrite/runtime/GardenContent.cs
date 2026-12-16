using System.Reflection;
using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using Godot;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib;
using STS2RitsuLib.Content;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Runtime;

public sealed class HBRGOSakiMemoryGardenCardPool : HBRGOSakiCardPool
{
    public override string Title => "hbrgo_saki_memory_garden";
    public override bool IsShared => true;
}

public sealed class HBRGOSakiInternalRelicPool : CustomRelicPoolModel
{
    public override bool IsShared => true;
}

internal static partial class GardenContent
{
    internal static void Register()
    {
        GardenGuests.Register();
        var registry = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        registry.RegisterCardLibraryCompendiumSharedPoolFilter<HBRGOSakiMemoryGardenCardPool>("memory_garden", "res://images/ui/memory_garden.png");
        registry.RegisterPower<KozueSpiritPower>();
        registry.RegisterPower<KozueSpiritShellPower>();
        registry.RegisterPower<BoostUpExtraTurnPower>();
        registry.RegisterPower<BoostUpFormDamagePower>();
        foreach (var memory in Gallery.All)
        {
            var type = Types[(int)memory.Id];
            if (type.GetCustomAttribute<CustomIDAttribute>()?.ID != memory.Key)
                throw new InvalidOperationException(memory.Key);
            registry.RegisterCard(typeof(HBRGOSakiMemoryGardenCardPool), type,
                ModelPublicEntryOptions.FromFullPublicEntry(memory.Key));
        }
        foreach (var type in RelicTypes)
            registry.RegisterRelic(typeof(HBRGOSakiInternalRelicPool), type,
                ModelPublicEntryOptions.FromFullPublicEntry(type.GetCustomAttribute<CustomIDAttribute>()!.ID));
    }

    internal static GardenCard Model(Member member) =>
        (GardenCard)ModelDb.GetById<CardModel>(ModelDb.GetId(Types[(int)member]));
    internal static IEnumerable<GardenCard> Deck(Player owner) => owner.Deck.Cards.OfType<GardenCard>();
    internal static RosterSet Team(Player owner) => RosterSet.From(Deck(owner).Select(c => c.Actor));
    internal static GardenCard? Owned(Player owner, Member member) => Deck(owner).FirstOrDefault(c => c.Actor == member);
    internal static bool Knows(Player owner, Member member, int id) =>
        Owned(owner, member)?.Effects.Has(id) == true &&
        (owner.Creature.CombatState == null || !State(owner).Suppressed.GetValueOrDefault(member).Has(id));

    internal static void RecordEncounters(Player? player, IEnumerable<string> ids)
    {
        if (player != null) ManualActions.Find(player)?.Remember(ids);
    }
}

public abstract partial class GardenCard : CardModel
{
    private protected GardenCard(Member member) : this(Gallery.Get(member)) { }

    private GardenCard(Memory memory) : base(memory.Cost, memory.Type switch
    {
        Kind.Attack => CardType.Attack, Kind.Power => CardType.Power, _ => CardType.Skill
    }, CardRarity.Rare, memory.Target switch
    {
        Aim.Enemy => TargetType.AnyEnemy, Aim.Random => TargetType.RandomEnemy,
        Aim.Player => TargetType.AnyPlayer, Aim.Ally => TargetType.AnyAlly,
        Aim.All => TargetType.AllEnemies, Aim.None => TargetType.None, _ => TargetType.Self
    }) => Entry = memory;

    internal Memory Entry { get; }
    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int Rita { get; internal set; }
    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int LastingPlays { get; internal set; }
    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int ProposalStage { get; internal set; }
    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public bool InMarriageVote { get; internal set; }
    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int LastingSkill { get; internal set; }
    public Member Actor => Entry.Id;
    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int[] UpgradeEffectOrder { get; protected set; } = [];
    internal Skills Effects => Skills.Read(UpgradeEffectOrder.Take(CurrentUpgradeLevel));
    internal bool U(int id) => Effects.Has(id);
    public override int MaxUpgradeLevel => Entry.Limit;
    internal bool CanAdvance => CurrentUpgradeLevel < MaxUpgradeLevel;
    public override TargetType TargetType
    {
        get
        {
            if (Entry == null) return base.TargetType;
            int c31 = Actor == Wakki && U(6) && IsMutable && Owner != null ? GardenContent.Team(Owner).Count(Squad.C31) : 0;
            if (Entry.Target is Aim.Ally or Aim.Player)
            {
                if (Effects.All(Actor)) return TargetType.AllAllies;
                if (Entry.Target == Aim.Ally && IsMutable && Owner?.Creature.CombatState is { } board &&
                    board.Allies.Count(GardenContent.SupportTarget) == 1)
                    return TargetType.Self;
            }
            if (Entry.Target == Aim.Enemy && Effects.All(Actor, c31)) return TargetType.AllEnemies;
            return base.TargetType;
        }
    }
    public override bool CanBeGeneratedByModifiers => false;
    protected override bool HasEnergyCostX => Entry != null && Effects.CostsX(Actor);
    protected override bool IsPlayable => Actor is not (Mutsumi or Yotsuha or Mari);
    public override bool GainsBlock => Actor == Taki;
    public override string PortraitPath => ImageHelper.GetImagePath("packed/card_portraits/hbrgo_saki/" + Entry.Portrait);
    public override string BetaPortraitPath => PortraitPath;

    public override IEnumerable<CardKeyword> CanonicalKeywords => Actor switch
    {
        Mutsumi => [CardKeyword.Eternal, CardKeyword.Innate, CardKeyword.Retain, CardKeyword.Unplayable],
        Yotsuha => [CardKeyword.Retain, CardKeyword.Unplayable],
        Mari => [CardKeyword.Unplayable],
        Tama or Kozue or Seira or Risa or Yuina or Chie or Mion or Kanata or Yingxia or Nanami => [CardKeyword.Exhaust],
        _ => []
    };
    protected override IEnumerable<DynamicVar> CanonicalVars => Actor switch
    {
        Tomori => [new IntVar("SingTogetherPower", 1)],
        Anon => [new IntVar("StrongestShieldPower", 1)],
        Nanami => [new IntVar("StrengthPower", 2)],
        _ => []
    };

    protected override void AfterCloned()
    {
        base.AfterCloned();
        UpgradeEffectOrder = [.. UpgradeEffectOrder];
    }

    protected override void OnUpgrade()
    {
        int index = CurrentUpgradeLevel - 1;
        var prior = Skills.Read(UpgradeEffectOrder.Take(index));
        int next = UpgradeEffectOrder.ElementAtOrDefault(index);
        if (index >= UpgradeEffectOrder.Length || !prior.Allows(Actor, next))
        {
            next = Enumerable.Range(0, Entry.Candidates).First(e => prior.Allows(Actor, e));
            UpgradeEffectOrder = [.. UpgradeEffectOrder.Take(index), next];
        }
        if (Effects.CostsX(Actor) && !prior.CostsX(Actor))
        {
            MockSetEnergyCost(new CardEnergyCost(this, Entry.Cost, true));
            InvokeEnergyCostChanged();
        }
        if (Effects.Discount(Actor) && !prior.Discount(Actor)) EnergyCost.UpgradeBy(-1);
        if ((Actor, next) is (Anon, 1) or (Soyo, 3) or (Yotsuha, 1) or (Miya, 6)) AddKeyword(CardKeyword.Innate);
        if ((Actor, next) is (Soyo, 4) or (Adelheid, 6) or (Monaka, 5)) AddKeyword(CardKeyword.Retain);
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        if (Actor is Ruka or Member.TezukaSaki && EnergyCost.CostsX)
        {
            MockSetEnergyCost(new CardEnergyCost(this, Entry.Cost, false));
            InvokeEnergyCostChanged();
        }
    }

    internal void ApplyOrder(int[] order)
    {
        int[] desired = Album.Normalize(Actor, order);
        if (UpgradeEffectOrder.Take(CurrentUpgradeLevel).SequenceEqual(desired)) return;
        CardEnergyCost? cost = null;
        if (CurrentUpgradeLevel > desired.Length ||
            !UpgradeEffectOrder.Take(CurrentUpgradeLevel).SequenceEqual(desired.Take(CurrentUpgradeLevel)))
        {
            cost = EnergyCost.Clone(this);
#if STS2_0115
            RemoveAllUpgradesInternal();
#else
            DowngradeInternal();
#endif
        }
        UpgradeEffectOrder = desired;
        while (CurrentUpgradeLevel < desired.Length && CanAdvance)
        {
            UpgradeInternal();
            FinalizeUpgradeInternal();
        }
        if (cost != null && cost.CostsX == EnergyCost.CostsX)
        {
            cost.SetCustomBaseCost(EnergyCost.GetWithModifiers(CostModifiers.None));
            MockSetEnergyCost(cost);
            InvokeEnergyCostChanged();
        }
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (card != this || !IsMutable || Owner?.Creature.CombatState is not { } battle || originalCost <= 0 ||
            HasEnergyCostX) return false;
        var enemies = battle.HittableEnemies;
        bool broken = enemies.Any(e => WorldBattle.For(battle).Read(e).BreakTurns > 0);
        if (Actor == Aina)
        {
            modifiedCost -= enemies.SelectMany(e => e.Powers).Where(p =>
                p.Type == MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff).Select(p => p.Id).Distinct().Count();
            if (U(6) && broken) modifiedCost -= 3;
        }
        if (Actor == Karen && U(6) && broken || Actor == Isuzu && U(3) && GardenContent.Team(Owner).Count(Squad.E31) >= 3
            || Actor == Miko && U(3) && enemies.Any(e => e.HasPower<MegaCrit.Sts2.Core.Models.Powers.VulnerablePower>()))
            modifiedCost--;
        if (Actor == Monaka && U(2) && GardenContent.State(Owner).Faith >= 5) modifiedCost = 0;
        modifiedCost = Math.Max(0, modifiedCost);
        return originalCost != modifiedCost;
    }

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay) =>
        GardenContent.Play(choiceContext, cardPlay, this);
}
