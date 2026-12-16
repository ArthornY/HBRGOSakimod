using BaseLib.Config;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Equipment;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Combat.Rewards;
using STS2RitsuLib.Networking.ManagedActions;
using static HBRGOSakiMod.Equipment.AttributeId;

namespace HBRGOSakiMod.Runtime;

internal static class EquipmentContent
{
    private static readonly Bonuses Empty = new([]);
    private static readonly RitsuLibManagedNetActionDescriptor<GearRequest> Network = new(
        "HBRGOSakiMod","hbr_equipment_command",command => command.Encode(),
        bytes => GearRequest.Decode(bytes) ?? throw new InvalidDataException("Bad equipment action."),
        ctx => ManualActions.Execute(ctx.Player,ctx.Message),GameActionType.Any);

    internal static void Register()
    {
        ModConfigRegistry.Register("HBRGOSakiMod",new HBRGOSakiConfig());
        RitsuLibManagedNetActions.Register(Network);
        ModRewardRegistry.Register(EquipmentReward.HbrEquipment,EquipmentReward.Restore);
    }

    internal static ShopContext Context(Player player)
    {
        var mari = GardenContent.Owned(player,Member.Mari);
        return new(player.PlayerRng.Seed,player.RunState.CurrentActIndex,player.Gold,
            CombatManager.Instance?.IsInProgress == true,mari != null,mari?.Effects ?? default,
            GardenContent.Team(player).Count(Squad.C31));
    }

    internal static BattleDrop Battle(Player player, CombatRoom combat) =>
        new(player.PlayerRng.Seed,HostSession.ForRoom(player,combat).Identifier,player.RunState.CurrentActIndex,
            combat.RoomType switch
            {
                RoomType.Boss => RoomRank.Boss, RoomType.Elite => RoomRank.Elite, _ => RoomRank.Ordinary
            },combat.Encounter?.Id.Entry.Contains("GOLD_OMEN_WEAK",StringComparison.Ordinal) == true);

    internal static GearChange? Preview(ElectronicSoldierManual31O manual, GearRequest order)
    {
        var player = manual.Owner;
        var room = player.RunState.CurrentRoom;
        BattleDrop? drop = order.Action == GearAction.Claim && room is CombatRoom combat ? Battle(player,combat) : null;
        return order.Apply(manual.Inventory,Context(player),drop);
    }

    internal static bool Send(Player player, GearRequest order) =>
        ManualActions.Find(player) is { } manual && Preview(manual,order) != null &&
        ManualActions.Submit(player,Network,order);

    internal static Bonuses Stats(Player? player) => ManualActions.Find(player)?.EquippedBonuses ?? Empty;
    internal static int Charge(Player player) => Stats(player).Native(CriticalRate);
    internal static IEnumerable<RollModifier> Roll(Player player, CardType type)
    {
        var gear = Stats(player);
        int points = gear.Native(Luck);
        int bonus = gear.Roll(type switch
        {
            CardType.Attack => CardKind.Attack, CardType.Skill => CardKind.Skill, CardType.Power => CardKind.Power,
            _ => CardKind.Other
        });
        if (points != 0) yield return new("Equipment",points,ModifierType.Flat);
        if (bonus != 0) yield return new("Ring",bonus);
    }

    internal static int Hits(CardModel? card)
    {
        if (card is HotaruCard hotaru)
        {
            if (hotaru.Rule.X) return Math.Max(1,hotaru.Owner.PlayerCombatState?.Energy ?? 1);
            var variable = hotaru.Rule.Values.FirstOrDefault(v => v.Name == "Repeat");
            return Math.Max(1,variable.Read(hotaru.IsUpgraded));
        }
        return 1;
    }
}

public partial class ElectronicSoldierManual31O
{
    private string serializedGear = "";
    private Loadout? inventory;
    private Bonuses? equippedBonuses;
    private bool changingGear;

    [SavedProperty] public string EquipmentData
    {
        get => serializedGear;
        protected set
        {
            serializedGear = value;
            inventory = null;
            equippedBonuses = null;
        }
    }

    internal Loadout Inventory => inventory ??= Loadout.Load(EquipmentData);
    internal Bonuses EquippedBonuses => equippedBonuses ??= Inventory.Active;

    internal async Task Trade(GearRequest command)
    {
        if (changingGear || EquipmentContent.Preview(this,command) is not { } trade) return;
        var before = EquipmentData;
        int gold = Owner.Gold;
        var shield = Owner.GetRelic<DeflectorProtection>();
        var previous = shield?.Resources;
        changingGear = true;
        try
        {
            EquipmentData = trade.Next.Save();
            if (trade.Spend > 0) await PlayerCmd.LoseGold(trade.Spend,Owner,GoldLossType.Spent);
            if (trade.Gain > 0) await PlayerCmd.GainGold(trade.Gain,Owner);
            if (previous != null) shield!.Resize(previous);
            Flash();
        }
        catch
        {
            if (Owner.Gold == gold) EquipmentData = before;
            throw;
        }
        finally { changingGear = false; }
    }

    public override Task AfterCreatureAddedToCombat(Creature creature)
    {
        if (creature.IsEnemy && creature.CombatState is { } battle) WorldBattle.For(battle).Prepare(creature);
        return Task.CompletedTask;
    }

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    {
        if (dealer == null || target == null || dealer.Side == target.Side || !props.IsPoweredAttack()) return 1;
        if (target == Owner.Creature && dealer.IsEnemy && dealer.CombatState is { } battle)
            return WorldBattle.For(battle).DamageScale *
                EquippedBonuses.Taken(Owner.RunState.CurrentRoom?.RoomType == RoomType.Boss);
        if (dealer.Player != Owner || !target.IsEnemy) return 1;
        var bonus = EquippedBonuses;
        bool dp = WorldBattle.Enemies(target)?.Read(target).Dp > 0;
        decimal pct = bonus[SkillDamage] + bonus.Effect(dp ? DpDamage : HpDamage,EquipmentContent.Hits(source));
        return 1 + pct / 100m;
    }

    private async Task WearEquipment()
    {
        var body = Owner.Creature;
        if (body.CombatState is not { } battle) return;
        var board = WorldBattle.For(battle);
        foreach (var enemy in battle.Enemies) board.Prepare(enemy);
        var bonuses = EquippedBonuses;
        var ctx = new BlockingPlayerChoiceContext();
        int strength = bonuses.Native(HBRGOSakiMod.Equipment.AttributeId.Strength), dexterity = bonuses.Native(Dexterity), block = bonuses.Native(Vitality);
        if (strength > 0) await PowerCmd.Apply<StrengthPower>(ctx,body,strength,body,null);
        if (dexterity > 0) await PowerCmd.Apply<DexterityPower>(ctx,body,dexterity,body,null);
        if (block > 0) await CreatureCmd.GainBlock(body,block,ValueProp.Unpowered,null);
        if (bonuses[PerfectStrike] <= 0 || Owner.PlayerCombatState == null) return;
        var changes = new List<CardTransformation>();
        foreach (var strike in Owner.PlayerCombatState.AllCards.Where(c => c.Rarity == CardRarity.Basic &&
                     c.Tags.Contains(CardTag.Strike) && c.IsTransformable && c is not PerfectedStrike).ToArray())
        {
            var replacement = battle.CreateCard<PerfectedStrike>(Owner);
            while (replacement.IsUpgradable && replacement.CurrentUpgradeLevel < strike.CurrentUpgradeLevel)
                CardCmd.Upgrade(replacement,CardPreviewStyle.None);
            changes.Add(new(strike,replacement));
        }
        if (changes.Count > 0) await CardCmd.Transform(changes,null,CardPreviewStyle.None);
    }
}
