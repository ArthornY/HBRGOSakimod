using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Saves.Runs;
using static HBRGOSakiMod.Runtime.GardenContent;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    private void Arrive(GardenBattle state, Member member)
    {
        if (!state.Arrived.Add(member)) return;
        var reunion = Owner.GetRelic<Garden31E>();
        if (!state.Reunion && state.Arrived.Count == 6 && Collection.Count(Squad.E31) == 6 &&
            reunion is { IsMelted: false })
        {
            state.Reunion = true;
            reunion.Flash();
            PersonalTurns.Grant(Owner);
        }
        reunion?.Sync(state);
    }

    public override Task AfterCardDrawnEarly(PlayerChoiceContext choices, CardModel card, bool fromHandDraw)
    {
        if (card.Owner == Owner && card.Type == CardType.Attack && GardenState.PendingPaint > 0)
        {
            var state = GardenState;
            state.Paint[card] = state.Paint.GetValueOrDefault(card) + state.PendingPaint;
            state.PendingPaint = 0;
        }
        return Task.CompletedTask;
    }

    internal void PrepareGardenPlay(CardPlay play)
    {
        if (play.Card.Owner != Owner) return;
        var state = GardenState;
        BeginHits(play, state);
        state.Current = play.Card;
        state.AttackRolling = play.Card.Type == CardType.Attack;
        state.Natural = state.Critical = state.AmplifyDebuff = false;
        if (state.AttackRolling && play.Card is not GardenCard) state.BeginAttack();
    }

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount)
    {
        if (card.Owner != Owner || card is not GardenCard memory || Owner.Creature.CombatState == null) return playCount;
        var state = GardenState;
        int status = state.Proposals.GetValueOrDefault(memory);
        if (status < 0) return playCount;
        int count = playCount + ProposalRules.Extra(status, memory.LastingPlays);
        if (memory.Actor == Sumomo && memory.U(1) && !state.Played.Contains(Sumomo)) count++;
        if (state.Dressed.GetValueOrDefault(memory) && !state.Automatic) count++;
        return count;
    }

    public override async Task AfterCardPlayedLate(PlayerChoiceContext choices, CardPlay play)
    {
        var card = play.Card;
        if (card.Owner != Owner || Owner.Creature.CombatState is not { } combat || Owner.PlayerCombatState is not { } piles) return;
        var state = GardenState;
        if (card is SharedCard form && !state.DiscountUsed && Learned(Nanami, 6) && GardenContent.Favoured(Owner, form))
            state.DiscountUsed = true;
        state.ActiveAttacks.Remove(card);
        bool natural = state.Natural;
        state.AttackRolling = state.Natural = state.Automatic = false;
        state.Current = null;
        bool attack = card.Type == CardType.Attack;
        if (attack) state.EndAttack();
        if (state.AmplifyDebuff && state.Debuffs > 0) state.Debuffs--;
        if (card is GardenCard value && state.Proposals.TryGetValue(value, out var proposal))
        {
            if (play.IsLastInSeries && proposal != ProposalRules.WholeBattle)
                Garden30G.SetStage(state, value, ProposalRules.Next(proposal));
            if (proposal < 0) return;
        }
        if (!play.IsFirstInSeries || !Owner.Creature.IsAlive) return;
        var team = Collection;
        bool firstAttack = state.Attacks == 0, firstOther = state.Cards == state.Attacks;
        state.Cards++;
        if (attack) state.Attacks++;
        state.Types.Add(card.Type);
        if (state.Paint.ContainsKey(card) && Learned(Iroha, 5)) Drive(Owner, 5);
        if (Held(Owner, Mutsumi) is { } mask)
        {
            if (attack && firstAttack && mask.U(5) && state.MutsumiDexterity < 3)
            {
                state.MutsumiDexterity++;
                await PowerCmd.Apply<DexterityPower>(choices, Owner.Creature, 1, Owner.Creature, mask);
            }
            else if (!attack && firstOther && mask.U(6) && state.MutsumiStrength < 3)
            {
                state.MutsumiStrength++;
                await PowerCmd.Apply<StrengthPower>(choices, Owner.Creature, 1, Owner.Creature, mask);
            }
        }
        if (card is GardenCard memory)
        {
            state.Memories++;
            if (state.Dressed.TryGetValue(memory, out var extra))
            {
                if (extra && Learned(Chie, 6)) state.Faith++;
                state.Dressed[memory] = Sample(100) + 1 > 100 - memory.Rita;
            }
            if (memory.Entry.BelongsTo(Squad.A31) && Learned(Tama, 1))
                foreach (var enemy in state.Talismans.Keys.ToArray())
                    if (enemy.IsAlive) state.Talismans[enemy] = Math.Min(10, state.Talismans[enemy] + 2);
            if (memory.Entry.BelongsTo(Squad.E31))
            {
                Arrive(state, memory.Actor);
                if (team.Count(Squad.E31) >= 4 && !state.Called && state.SisterCalls < 2 && combat.HittableEnemies.Any())
                {
                    state.Called = true;
                    var candidates = piles.DrawPile.Cards.OfType<GardenCard>().Where(c => c.Entry.BelongsTo(Squad.E31)
                        && c.Actor != Yotsuha && c.Actor != memory.Actor).ToArray();
                    if (candidates.Length > 0)
                    {
                        state.SisterCalls++;
                        var selected = candidates[Sample(candidates.Length)];
                        var targets = combat.HittableEnemies.ToArray();
                        await CardCmd.AutoPlay(choices, selected, selected.TargetType == TargetType.AnyEnemy
                            ? targets[Sample(targets.Length)] : null);
                    }
                }
            }
            if (team.Family && !state.FamilyUsed && memory.Actor is Ichigo or Sumomo)
            {
                Member other = memory.Actor == Ichigo ? Sumomo : Ichigo;
                if (Held(Owner, other) == null && piles.DrawPile.Cards.Concat(piles.DiscardPile.Cards)
                    .OfType<GardenCard>().FirstOrDefault(c => c.Actor == other) is { } relative)
                {
                    state.FamilyUsed = true;
                    await CardPileCmd.Add(relative, PileType.Hand);
                }
            }
        }
        if (card is HighSongHbrgoSaki)
        {
            if (Learned(Tomori, 4)) await CardPileCmd.Draw(choices, 2, Owner);
            if (team.AwardLevels == 2) await Transfer(Owner, Squad.MyGo, free: true);
        }
        if (card is ShadowDanceSongHbrgoSaki or BlueSkySongHbrgoSaki or LostDaysSongHbrgoSaki &&
            Learned(Tomori, 3) && SharedPlay.For(Owner) is { } music) music.RaiseSongStart();
        if (state.Step >= 0 && card is not GardenCard { Actor: Vritika })
        {
            if (state.Step < 3)
            {
                state.Step = state.StepBonus(card) > 0 ? state.Step + 1 : -1;
                if (state.Step == 3)
                {
                    await PlayerCmd.GainEnergy(1, Owner);
                    await CardPileCmd.Draw(choices, 1, Owner);
                    if (Learned(Vritika, 4)) foreach (var ally in combat.Players) Recover(ally, 5);
                }
            }
            if (state.Step >= 0 && attack && Learned(Vritika, 6) && combat.HittableEnemies.ToArray() is { Length: > 0 } foes)
                await Strike(choices, Owner, null, foes[Sample(foes.Length)], Hit.Skill(50));
        }
        if (natural && Held(Owner, Rana) is { } rana && rana.U(0) && combat.HittableEnemies.Any())
            await CardCmd.AutoPlay(choices, rana, null);
        if (!attack || !combat.HittableEnemies.Any()) return;
        if (natural && card is not GardenCard && state.Active.Contains(Megumi))
        {
            Creature[] targets = Learned(Megumi, 3) && !state.MegumiTriggered || card.TargetType == TargetType.AllEnemies
                ? combat.HittableEnemies.ToArray() : play.Target is { IsAlive: true } t ? [t] : [];
            state.MegumiTriggered = true;
            foreach (var e in targets)
            {
                await PowerCmd.Apply<WeakPower>(choices, e, 2, Owner.Creature, card);
                await PowerCmd.Apply<VulnerablePower>(choices, e, (Learned(Megumi, 7) ? 2 : 1) *
                    (Learned(Megumi, 5) ? 2 : 1), Owner.Creature, card);
            }
        }
        if (!state.Followed && !card.EnergyCost.CostsX && play.Resources.EnergySpent <= 1 &&
            Held(Owner, Yotsuha) is { } follow && follow.U(4) && play.Target is { IsAlive: true, IsEnemy: true } target)
        {
            state.Followed = true;
            Arrive(state, Yotsuha);
            for (int i = 0; i < 2 && target.IsAlive; i++)
                await Strike(choices, Owner, follow, target, Hit.Skill(50) with { DestructionGainMultiplier = 1.625m });
        }
        if (!play.IsAutoPlay && state.EchoUsed < state.EchoLayers)
        {
            state.EchoUsed++;
            await Echo(choices, play.Target);
        }
    }

    private async Task Echo(PlayerChoiceContext choices, Creature? main)
    {
        if (Owner.Creature.CombatState is not { } combat) return;
        int max = Learned(Soyo, 1) ? 5 : Learned(Soyo, 0) ? 4 : 3;
        var dice = RollControl.Create(Owner);
        for (int i = 0; i < max && combat.HittableEnemies.Any() && Owner.Creature.IsAlive; i++)
        {
            var roll = dice.Roll(new RollRequest(CardKind.Attack)
            {
                Use = RollUse.Additional, Advantage = Learned(Soyo, 6) ? 1 : 0,
                Modifiers = [new RollModifier("Garden", GardenContent.RollBonus(Owner))]
            });
            if (!roll.Best.Critical && roll.Best.Score < (int)(50 * Math.Pow(1.5, i))) break;
            var rarity = Sample(100) switch { < 60 => CardRarity.Common, < 90 => CardRarity.Uncommon, _ => CardRarity.Rare };
            var pool = Owner.Deck.Cards.Where(c => c.Type == CardType.Attack && c.Rarity == rarity &&
                !c.Keywords.Contains(CardKeyword.Unplayable)).ToArray();
            var enemies = combat.HittableEnemies.ToArray();
            var target = enemies[Sample(enemies.Length)];
            if (pool.Length == 0)
            {
                int value = rarity switch { CardRarity.Rare => 24, CardRarity.Uncommon => 12, _ => 6 };
                foreach (var e in i >= 3 ? enemies : new[] { target }) await Strike(choices, Owner, null, e, new Hit(value));
            }
            else
            {
                var original = pool[Sample(pool.Length)];
                var copy = combat.CreateCard(ModelDb.GetById<CardModel>(original.Id), Owner);
                if (copy is GardenCard item) SyncSkills(item);
                else if (original.IsUpgraded && copy.IsUpgradable) CardCmd.Upgrade(copy);
                await CardCmd.AutoPlay(choices, copy, copy.TargetType == TargetType.AnyEnemy ? target : null);
            }
            if (i == 4 && main is { IsAlive: true, IsEnemy: true })
                await WorldBattle.Hit(choices, Owner, null, main, new Hit(main.MaxHp * .3m) { Kind = HitKind.Fixed });
        }
    }

    public override async Task AfterFlush(PlayerChoiceContext choices, Player player, IReadOnlyCollection<CardModel> flushed,
        IReadOnlyCollection<CardModel> retained)
    {
        if (player != Owner || GardenState.MakiReturned) return;
        if (flushed.OfType<GardenCard>().FirstOrDefault(c => c.Actor == Maki && c.U(6) &&
            c.Pile?.Type == PileType.Discard) is { } maki)
        {
            GardenState.MakiReturned = true;
            await CardPileCmd.Add(maki, PileType.Hand);
        }
    }

    public override Task AfterCardChangedPilesLate(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (oldPileType == PileType.Deck && card.IsMutable && card.Owner == Owner &&
            card.Pile?.Type != PileType.Deck) GardenRemovedCards++;
        return Task.CompletedTask;
    }

    public override bool TryModifyRewards(Player player, List<Reward> rewards, AbstractRoom? room)
    {
        if (player != Owner || room is not CombatRoom battle) return false;
        int before = rewards.Count;
        if (Learned(Rana, 2)) rewards.Add(new CardReward(CardCreationOptions.ForRoom(Owner, battle.RoomType), 3, Owner));
        if (Learned(Mutsumi, 1) && battle.RoomType is RoomType.Elite or RoomType.Boss)
            rewards.Add(new CardRemovalReward(Owner));
        return before != rewards.Count;
    }
}
