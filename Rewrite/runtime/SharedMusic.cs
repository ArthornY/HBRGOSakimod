using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.Shared.Technique;

namespace HBRGOSakiMod.Runtime;

public abstract partial class SharedCard
{
    private int SongAmount => SharedRules.SongAmount(
        IsMutable && Owner != null ? SharedPlay.For(Owner)?.Song ?? 0 : 0, CurrentUpgradeLevel);
    private int Tier => Math.Min(SongAmount, 3);
    public override string Title => Move switch
    {
        ShadowDanceSong or BlueSkySong or LostDaysSong =>
            new LocString("cards", $"{Spec.Key}.level{Tier}Title").GetFormattedText(),
        RedCrimsonExtraStrike when HBRGOSakiConfig.UseBigDogChewCardFace =>
            new LocString("cards", Spec.Key + ".bigDogChewTitle").GetFormattedText() + (IsUpgraded ? "+" : ""),
        _ => base.Title
    };
    private string Lyrics()
    {
        var description = new LocString("cards", $"{Spec.Key}.level{Tier}Description");
        description.Add("HighSongReturnDescription", new LocString("cards",
            "HIGH_SONG_HBRGO_SAKI.return" + (Move == LostDaysSong ? "Draw" : "Discard") + "Description"));
        description.Add("energyPrefix", "hbrgosaki");
        if (Move == ShadowDanceSong) description.Add("Energy", 2);
        return description.GetFormattedText();
    }

    private async Task PerformSong(PlayerChoiceContext choices, SharedState state, Creature? target, Player[] party)
    {
        var singer = Owner.Creature;
        int level = Tier, stacks = SongAmount;
        state.ScheduleSong(Move);
        if (Move == ShadowDanceSong)
        {
            var unit = target ?? singer;
            await PowerCmd.Apply<StrengthPower>(choices, unit, stacks, singer, this);
            if (level >= 2 && unit.Player is { } beneficiary)
            {
                await PlayerCmd.GainEnergy(2, beneficiary);
                await CardPileCmd.Draw(choices, 2, beneficiary);
            }
            if (level == 3)
                foreach (var friend in party)
                    if (friend.Creature.IsAlive) PersonalTurns.Grant(friend);
            return;
        }
        if (Move == BlueSkySong)
        {
            var team = singer.CombatState?.GetTeammatesOf(singer).Where(c => c.IsAlive).ToArray() ?? [];
            foreach (var ally in team)
            {
                await PowerCmd.Apply<DexterityPower>(choices, ally, stacks, singer, this);
                if (ally.Player == null || SharedPlay.For(ally.Player) is not { } response) continue;
                response.BlueSkyBonus += (level - 1) * stacks;
                if (level == 3) response.Guard = true;
            }
            if (level == 3 && singer.CombatState is { } battle &&
                !battle.HittableEnemies.Any(e => e.Monster?.NextMove?.Intents.Any(i => i is AttackIntent) == true))
                foreach (var enemy in battle.HittableEnemies.ToArray())
                    await WorldBattle.Hit(choices, Owner, this, enemy, new Hit(12 + 2 * level));
            return;
        }
        if (level == 3)
        {
            long criticals = singer.CombatState?.Players.Sum(p => (long)(p.GetRelic<SoulOfAnchor>()?.History.Criticals ?? 0)) ?? 0;
            state.AddCriticalSongs(criticals);
            stacks = SongAmount;
        }
        foreach (var friend in party)
        {
            StarterHost.RewardCharge(friend, stacks);
            if (SharedPlay.For(friend) is not { } support) continue;
            if (level >= 2) support.TinyMoments = true;
            if (level == 3) support.LostMelody++;
        }
    }
}

public sealed partial class StarterHost
{
    internal static Form CurrentForm(Player player) => Sessions.TryGetValue(player, out var host) && host.Active
        ? host.fighter.Stance.Current : Form.Normal;
    internal static bool Bow(Player player) => CurrentForm(player) == Form.Bow;
}

public sealed partial class DeflectorProtection
{
    private async Task StartMusic()
    {
        if (Owner.Creature.CombatState is not { } battle || SharedPlay.For(Owner) is not { } state ||
            DriveHost.CurrentToken(Owner) != null) return;
        state.PrepareTurn();
        if (state.ReturnSongToDraw is not { } toDraw) return;
        state.ReturnSongToDraw = null;
        var existing = Owner.PlayerCombatState!.AllCards.OfType<HighSongHbrgoSaki>()
            .FirstOrDefault(c => !c.HasBeenRemovedFromState);
        var destination = toDraw ? PileType.Draw : PileType.Discard;
        if (existing == null)
            await CardPileCmd.AddGeneratedCardToCombat(battle.CreateCard<HighSongHbrgoSaki>(Owner), destination, Owner);
    }

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    =>
        target == Owner.Creature && props.IsPoweredAttack() && SharedPlay.For(Owner)?.Crimson > 0 ? 2 : 1;

    public override decimal ModifyBlockMultiplicative(Creature target, decimal block, ValueProp props,
        CardModel? cardSource, CardPlay? cardPlay)
    {
        if (target != Owner.Creature || SharedPlay.For(Owner) is not { } state) return 1;
        decimal factor = (state.Outgoing < 1 ? 1.25m : 1) * (state.Crimson > 0 ? 2 : 1);
        return state.Focus && StarterHost.Bow(Owner) ? factor * .75m : factor;
    }
    public override async Task AfterBlockGained(Creature creature, decimal amount, ValueProp props, CardModel? cardSource)
    {
        if (creature == Owner.Creature && amount >= 48 && StarterHost.Bow(Owner) && SharedPlay.For(Owner)?.Focus == true)
            await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), creature, decimal.Floor(amount / 48), creature, cardSource);
    }

#if STS2_0115
    public override decimal ModifyHpLostBeforeOsty(Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, DamagePreviewTiming timing)
#else
    public override decimal ModifyHpLostBeforeOsty(Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource)
#endif
    {
        if (target != Owner.Creature || amount <= 0 || SharedPlay.For(Owner) is not { Guard: true } music) return amount;
#if STS2_0115
        if (timing != DamagePreviewTiming.None) return 0;
#endif
        music.Guard = false;
        return 0;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardModel, object> freeCards = new();
    public override bool TryModifyEnergyCostInCombatLate(CardModel card, decimal amount, out decimal modifiedAmount)
    {
        modifiedAmount = amount;
        if (!IsMutable || !card.IsMutable || card.Owner != Owner) return false;
        freeCards.Remove(card);
        if (SharedPlay.For(Owner) is not { } music ||
            !Selections.WaiveEnergy(music.LostMelody, amount, card.EnergyCost.CostsX)) return false;
        modifiedAmount = 0;
        freeCards.GetOrCreateValue(card);
        return true;
    }

    public override Task BeforeCardPlayed(CardPlay play)
    {
        if (play.Card.Owner == Owner && Selections.SpendWaiver(freeCards.Remove(play.Card), play.IsAutoPlay,
            play.IsFirstInSeries, play.Card.EnergyCost.CostsX) && SharedPlay.For(Owner) is { LostMelody: > 0 } music)
            music.LostMelody--;
        return Task.CompletedTask;
    }
}
