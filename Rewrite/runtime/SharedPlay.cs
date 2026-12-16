using System.Runtime.CompilerServices;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Senses;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interactions.RightClick;

namespace HBRGOSakiMod.Runtime;

[CustomID("RESTORATION_MOMENT")]
public sealed class RestorationMoment() : StarterRelic("restoration_moment.png"), IModRightClickableRelic, IModRightClickableModel
{
    [SavedProperty] public int Counter { get; private set; }
    [SavedProperty] public int SpentThisCombat { get; private set; }
    [SavedProperty] public bool HasSummonedThisCombat { get; private set; }
    public override bool ShowCounter => IsMutable;
    public override int DisplayAmount => Counter;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar("RedCrimsonLevel", 1)];
    internal void Adjust(int count)
    {
        int next = (int)Math.Clamp((long)Counter + count, 0, int.MaxValue);
        if (next < Counter) SpentThisCombat += Counter - next;
        Counter = next;
        DynamicVars["RedCrimsonLevel"].BaseValue = SharedRules.RedLevel(Counter);
        InvokeDisplayAmountChanged();
    }
    public override Task AfterCombatEnd(CombatRoom room)
    {
        Adjust(room.RoomType switch { RoomType.Boss => 20, RoomType.Elite => 10, _ => 5 });
        SpentThisCombat = 0;
        HasSummonedThisCombat = false;
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }
    internal bool Eligible => IsMutable && !HasSummonedThisCombat && Owner.Creature.IsAlive &&
        Owner.Creature.CombatState is { CurrentSide: CombatSide.Player } combat &&
        !combat.Allies.Any(a => a.IsAlive && a.PetOwner == Owner && a.Monster is RedCrimson) &&
        CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding &&
        CombatManager.Instance.PlayersTakingExtraTurn.Count == 0;
    public bool CanHandleRightClickLocal(ModRightClickContext context) => Eligible && !CombatManager.Instance.PlayerActionsDisabled;
    public bool CanExecuteRightClick(ModRightClickExecutionContext context) => Eligible;
    public Task OnRightClick(ModRightClickExecutionContext context) => Summon();
    internal async Task Summon()
    {
        if (!Eligible || Owner.Creature.CombatState is not { } board) return;
        HasSummonedThisCombat = true;
        try
        {
            var summon = (RedCrimson)ModelDb.Monster<RedCrimson>().ToMutable();
            summon.Level = SharedRules.RedLevel(Counter);
            var pet = board.CreateCreature(summon, Owner.Creature.Side, null);
            await PlayerCmd.AddPet(pet, Owner);
            if (SharedPlay.For(Owner)?.Released == true) summon.RaiseLevel();
            else pet.PrepareForNextTurn(board.HittableEnemies);
            Status = RelicStatus.Active;
        }
        catch { HasSummonedThisCombat = false; throw; }
    }
}

internal static class SharedPlay
{
    private static readonly ConditionalWeakTable<ICombatState, Dictionary<Player, SharedState>> States = new();
    internal static SharedState? For(Player? owner)
    {
        if (owner?.Creature.CombatState is not { } battle) return null;
        var byPlayer = States.GetValue(battle, _ => new(ReferenceEqualityComparer.Instance));
        if (!byPlayer.TryGetValue(owner, out var state))
            byPlayer[owner] = state = new() { TwinRune = () => HextechLoader.HasDoubleSwordsDoubleRune(owner.Creature) };
        return state;
    }

    internal static Hit Boost(Player owner, Hit hit)
    {
        if (For(owner) is not { } state || hit.Kind != HitKind.Attack) return hit;
        return hit with
        {
            AttackPercent = hit.AttackPercent + state.AttackBoost + state.Loan * .5m + (state.Crimson > 0 ? 100 : 0),
            FinalMultiplier = hit.FinalMultiplier * state.Outgoing * (state.Maids > 0 ? 1.5m : 1m)
        };
    }

    internal static async Task End(Player owner, PlayerChoiceContext choices)
    {
        if (For(owner) is not { } state) return;
        int strength = state.TemporaryStrength, dexterity = state.TemporaryDexterity;
        if (GardenContent.IsExtra(owner)) return;
        if (owner.GetRelic<DeflectorProtection>() is { } protection && state.CrimsonLoss(protection.Dp) is > 0 and var lost)
            protection.Store(protection.Resources.SpendDp(lost));
        state.FinishTurn();
        if (owner.Creature.IsAlive && strength > 0)
            await PowerCmd.Apply<StrengthPower>(choices, owner.Creature, -strength, owner.Creature, null);
        if (owner.Creature.IsAlive && dexterity > 0)
            await PowerCmd.Apply<DexterityPower>(choices, owner.Creature, -dexterity, owner.Creature, null);
    }
}

public sealed partial class DeflectorProtection
{
    private int borrowedHp;
    private bool openingDraw;
    public override Task BeforeHandDraw(Player player, PlayerChoiceContext choices, ICombatState combatState)
    {
        if (player != Owner || Owner.PlayerCombatState == null) return Task.CompletedTask;
        if (openingDraw) return StartMusic();
        return FirstDraw(choices);
    }
    private async Task FirstDraw(PlayerChoiceContext choices)
    {
        await StartMusic();
        openingDraw = true;
        await Open(choices);
    }
    private async Task Open(PlayerChoiceContext choices)
    {
        foreach (var card in Owner.PlayerCombatState!.DrawPile.Cards.OfType<BeyondProtectionHbrgoSaki>().ToArray())
            await CardCmd.AutoPlay(choices, card, null);
    }
    internal async Task Borrow(decimal removed)
    {
        int hp = (int)(removed / 2);
        if (hp == 0) return;
        borrowedHp += hp;
        var self = Owner.Creature;
        var prior = Resources;
        await CreatureCmd.SetMaxHp(self, self.MaxHp + hp);
        Store(Resources.WithResources(self.CurrentHp, prior.Dp, self.Block));
        await CreatureCmd.Heal(self, hp);
    }
    public override async Task AfterCombatEnd(CombatRoom room)
    {
        openingDraw = false;
        if (returnedShield <= 0) return;
        int maximum = Math.Max(1, Owner.Creature.MaxHp - borrowedHp);
        borrowedHp = 0;
        await CreatureCmd.SetMaxHp(Owner.Creature, maximum);
        Store(Resources.WithResources(Owner.Creature.CurrentHp, Math.Min(MaxDp, Dp + returnedShield)));
        returnedShield = 0;
    }
    internal int returnedShield;
    public override decimal ModifyHandDraw(Player player, decimal count)
    {
        if (player != Owner || SharedPlay.For(player) is not { } state) return count;
        return count + state.FateDraw + state.LastStandDraw;
    }
    public override async Task AfterEnergyReset(Player player)
    {
        if (Owner == player && SharedPlay.For(player)?.LastStandDraw > 0)
            await PlayerCmd.GainEnergy(1, player);
    }
    public override async Task BeforeSideTurnStart(PlayerChoiceContext choices, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combat)
    {
        if (side != Owner.Creature.Side || !participants.Contains(Owner.Creature) ||
            SharedPlay.For(Owner) is not { Crimson: > 0 }) return;
        if (StarterHost.CurrentMode(Owner) == Requirement.Scythe)
            Owner.GetRelic<RestorationMoment>()?.Adjust(-2);
        await CardPileCmd.Draw(choices, Owner);
    }

    public override Task AfterPlayerTurnStart(PlayerChoiceContext choices, Player player)
    {
        if (player == Owner && SharedPlay.For(player) is { } state) state.Rounds++;
        return Task.CompletedTask;
    }
    public override async Task AfterCardPlayed(PlayerChoiceContext choices, CardPlay play)
    {
        if (play.Card.Owner != Owner || SharedPlay.For(Owner) is not { } state) return;
        freeCards.Remove(play.Card);
        if (play.IsFirstInSeries)
        {
            if (!play.IsAutoPlay) state.ManualPlays++;
            if (play.Card.Type == CardType.Attack && state.Maids > 0) state.Maids--;
            if (state.FateDraw > 0 && play.Target is { IsEnemy: true, IsAlive: true } foe)
                await HostCommands.LoseMaxHp(choices, foe, state.FateDraw * 3, play.Card);
        }
        await AfterFormPlay(choices, play, state);
    }
}
