using HarmonyLib;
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
    [SavedProperty] public int GardenRemovedCards { get; internal set; }
    private GardenBattle GardenState => State(Owner);
    private RosterSet Collection => Team(Owner);
    private bool Learned(Member actor, int skill) => Knows(Owner, actor, skill);
    private int Sample(int n) => Owner.RunState.Rng.Niche.NextInt(n);
    private bool Extra => GardenContent.IsExtra(Owner);

    public override async Task BeforeHandDrawLate(Player player, PlayerChoiceContext choices, ICombatState combat)
    {
        if (player != Owner || Owner.PlayerCombatState is not { } piles || !Owner.Creature.IsAlive) return;
        var team = Collection;
        var state = GardenState;
        state.StartTurn(DriveHost.CurrentToken(Owner) != null);
        if (!Extra) AdvanceSupport(Owner);
        if (!Extra && state.Turn == 1)
        {
            GardenLanguages.Begin(Owner, team);
            await EnsureRelics(Owner, team);
            Owner.GetRelic<Garden31E>()?.Sync(state);
            Owner.GetRelic<Garden30G>()?.Prepare(state);
            foreach (var item in piles.DrawPile.Cards.OfType<GardenCard>().Where(c => c.Actor == Mari).ToArray())
                await CardPileCmd.RemoveFromCombat(item, true);
            if (Owner.GetRelic<Garden31A>() is { Live: true } live) { Morale(Owner, 2); live.Live = false; }
            state.Amulets = team.Count(Squad.B31) >= 2 ? team.Count(Squad.B31) : 0;
            if (team.Count(Squad.F31) >= 2)
            {
                var f = piles.DrawPile.Cards.OfType<GardenCard>().Where(c => c.Entry.BelongsTo(Squad.F31)).ToList();
                while (f.Count > 0)
                {
                    int index = Sample(f.Count);
                    await CardPileCmd.Add(f[index], PileType.Draw, CardPilePosition.Top, skipVisuals: true);
                    f.RemoveAt(index);
                }
            }
            if (team.Has(Charlotta) && team.Cross > 0 && Owner.GetRelic<DeflectorProtection>() is { } dp)
            {
                state.ExtraDp = dp.MaxDp * (team.Cross * 5) / 100;
                var prior = dp.Resources;
                dp.Store(prior.WithResources(prior.Hp, prior.Dp + state.ExtraDp, prior.Block, prior.DpCeilingPercent));
            }
            if (team.Has(Vritika) && team.Cross > 0)
            {
                var strongest = combat.Players.Where(p => Team(p).Has(Vritika)).MaxBy(p => Team(p).Cross);
                if (strongest == Owner)
                    await PowerCmd.Apply<WeakPower>(choices, combat.HittableEnemies.ToArray(), team.Cross, Owner.Creature, null);
            }
            if (Learned(Tama, 4)) foreach (var enemy in combat.HittableEnemies) state.Talismans[enemy] = 1;
            if (Learned(Rana, 4)) state.RanaTrait = Sample(3) + 1;
            if (Learned(Akari, 4)) state.Negative = 5;
            if (Learned(Minori, 4)) Drive(Owner, 10);
            if (GardenContent.Owned(Owner, Risa) is { } tonic && tonic.U(5))
                foreach (var unit in combat.Allies.Where(c => SupportTarget(c) &&
                    (c == Owner.Creature || c.PetOwner == Owner)).ToArray())
                    await ChangeDp(choices, unit, 10, tonic, 120);
            if (Learned(Nina, 5)) state.Makeup = true;
            if (Learned(Tomori, 6)) await PotionCmd.TryToProcure<PotionShapedRock>(Owner);
            foreach (var satomi in GardenContent.Deck(Owner).Where(c => c.Actor == Satomi && c.U(4)).ToArray())
                await Rice(satomi);
            int energy = (Learned(Member.TezukaSaki, 5) ? 1 : 0) + (Learned(Yayoi, 5) ? 1 : 0);
            if (energy > 0) await PlayerCmd.GainEnergy(energy, Owner);
        }
        if (team.Count(Squad.B31) >= 6 && state.Amulets <= 0) state.Amulets = 1;
        if (team.Count(Squad.D31) is int cap && cap >= 2)
        {
            state.Intel = Math.Min(cap, state.Intel + 1);
            if (state.Intel == 6 && !state.Peak)
            {
                state.Peak = true;
                Owner.GetRelic<Garden31D>()?.Paid(true);
                foreach (var ally in combat.Players) Morale(ally, 4);
                await CardPileCmd.Draw(choices, 2, Owner);
            }
        }
        if (!Extra && state.FormationTurns > 0) Recover(Owner, 5);
        if (state.FutureEnergy > 0) { await PlayerCmd.GainEnergy(state.FutureEnergy, Owner); state.FutureEnergy = 0; }
        if (!Extra && state.DelayEnergy > 0) { await PlayerCmd.LoseEnergy(state.DelayEnergy, Owner); state.DelayEnergy = 0; }
        if (Extra && Learned(Tsukasa, 2)) await PlayerCmd.GainEnergy(1, Owner);
        if (Extra && Learned(Tsukasa, 5)) foreach (var ally in combat.Allies.Where(SupportTarget)) SupportCombo(ally, 1);
    }

    public override decimal ModifyHandDrawLate(Player player, decimal count) =>
        player == Owner && !Extra && GardenState.Turn <= 1 && Collection.Has(Yingxia) ? count + Collection.Cross : count;

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext choices, Player player)
    {
        if (player != Owner || Owner.Creature.CombatState is not { } combat || Owner.PlayerCombatState is not { } piles) return;
        var state = GardenState;
        var team = Collection;
        if (!Extra && state.Turn == 1)
            foreach (var item in piles.AllCards.OfType<GardenCard>().Where(c =>
                c.Actor == Tomori && c.U(0) || c.Actor == Byakko && c.U(6)).ToArray())
                if (item.Pile?.Type is PileType.Hand or PileType.Draw) await CardCmd.AutoPlay(choices, item, null);
        if (!Extra && Held(Owner, Mutsumi) is { } mutsumi)
        {
            if (mutsumi.U(0)) await PlayerCmd.GainGold(2, Owner);
            if (mutsumi.U(3) && state.Turn <= 2) await PlayerCmd.GainEnergy(1, Owner);
        }
        if (DriveHost.CurrentToken(Owner) != null) await GardenSpirit.Act(choices, Owner);
        else if (Owner.Character is HbrgoSaki30A && Learned(Nanami, 6))
            await ThirtyABridge.Action(choices, Owner);
        if (!Extra && team.Chatter > 0) await Interjections(choices, combat, team);
        if (team.Count(Squad.F31) >= 4)
        {
            var cards = piles.Hand.Cards.OfType<GardenCard>().Where(c => c.Entry.BelongsTo(Squad.F31) &&
                !c.EnergyCost.CostsX && c.Entry.Cost >= 0).ToArray();
            if (cards.Length > 1)
            {
                int least = cards.Min(c => c.EnergyCost.GetWithModifiers(CostModifiers.All));
                foreach (var c in cards) c.EnergyCost.SetThisTurn(Math.Max(0, least), true);
            }
        }
        if (team.Count(Squad.G30) >= 2 && Owner.GetRelic<Garden30G>() is { } group) await group.Propose(choices, state);
        if (!Extra && state.Active.Contains(Tomori) && state.Turn > 1 && SharedPlay.For(Owner)?.PrepareSong(1) == true)
            await CardPileCmd.AddGeneratedCardToCombat(combat.CreateCard<HighSongHbrgoSaki>(Owner), PileType.Hand, Owner);
        if (state.Active.Contains(Mua))
        {
            if (Learned(Mua, 1)) state.Faith++;
            int times = state.Faith / 5;
            state.Faith %= 5;
            if (times > 0)
            {
                Drive(Owner, 50 * times);
                if (Learned(Mua, 2))
                    foreach (var ally in combat.Players) { Recover(ally, times * 10, 120); State(ally).Eye = true; }
            }
            if (DriveHost.IsPlaying(Owner) && Learned(Mua, 5)) state.Buff(85, 1);
        }
        if (state.Active.Contains(Maria))
            foreach (var ally in combat.Players) State(ally).TurnUp += Math.Min(10, state.Faith) * 5;
        if (state.Active.Contains(Miya) && combat.HittableEnemies.Any())
        {
            var candidates = combat.HittableEnemies.Where(c => FragilePower.Count(c) == 0).ToArray();
            if (candidates.Length == 0) candidates = combat.HittableEnemies.ToArray();
            var chosen = candidates[Sample(candidates.Length)];
            Creature[] targets = Learned(Miya, 2) ? combat.HittableEnemies.ToArray() : [chosen];
            foreach (var e in targets)
            {
                await FragilePower.Apply(choices, e, 3, Owner.Creature);
                if (Learned(Miya, 3)) await PowerCmd.Apply<WeakPower>(choices, e, 1, Owner.Creature, null);
            }
            if (Learned(Miya, 1)) await Strike(choices, Owner, null, chosen, Hit.Skill(107));
        }
    }

    private async Task Interjections(PlayerChoiceContext choices, ICombatState combat, RosterSet team)
    {
        var candidates = Gallery.All.Where(c => c.BelongsTo(Squad.A31) && team.Has(c.Id)).ToList();
        for (int i = 0; i < team.Chatter; i++)
        {
            int slot = Sample(candidates.Count);
            var selected = candidates[slot];
            candidates.RemoveAt(slot);
            // Display the actual die used by this effect without consuming a second roll.
            int raw = selected.Id is Tsukasa or Karen ? Sample(100)+1 : 0;
            PresentationCue.Interject(Owner, selected.Id, raw:raw);
            var enemies = combat.HittableEnemies.ToArray();
            switch (selected.Id)
            {
                case Ruka: Morale(Owner, 1); break;
                case Yuki: GardenState.Debuffs++; break;
                case Megumi when enemies.Length != 0:
                    await WorldBattle.Hit(choices, Owner, null, enemies[Sample(enemies.Length)], new Hit(3) { Kind = HitKind.Fixed });
                    break;
                case Tama: Recover(Owner, 5); break;
                case Tsukasa when raw >= 76:
                    await PowerCmd.Apply<VulnerablePower>(choices, enemies, 1, Owner.Creature, null);
                    break;
                case Karen: GardenState.TurnUp += raw / 4; break;
            }
        }
    }

    public override async Task BeforeSideTurnEndEarly(PlayerChoiceContext choices, CombatSide side, IEnumerable<Creature> participants)
    {
        if (Owner.Creature.CombatState is not { } combat || !Owner.Creature.IsAlive) return;
        var state = GardenState;
        state.FamilyUsed = false;
        if (side != CombatSide.Player || !participants.Contains(Owner.Creature) || Owner.PlayerCombatState is not { } piles) return;
        foreach (var c in piles.Hand.Cards.OfType<GardenCard>().ToArray())
        {
            if (state.KeepMemories) c.GiveSingleTurnRetain();
            switch (c.Actor)
            {
                case Mutsumi when c.U(4) && GardenRemovedCards > 0:
                    foreach (var e in combat.HittableEnemies.ToArray())
                        await WorldBattle.Hit(choices, Owner, c, e, new Hit(GardenRemovedCards) { Kind = HitKind.Fixed });
                    break;
                case Adelheid when c.U(6): state.Grow(Adelheid, 10); break;
                case Monaka when c.U(5): state.Faith++; break;
                case Yotsuha:
                    Arrive(state, Yotsuha);
                    if (!c.U(0) || state.YotsuhaTurns++ % 2 == 0) state.Buff((c.U(0) ? 75 : 50) + state.YotsuhaCharge, 1);
                    if (c.U(2))
                        foreach (var e in combat.HittableEnemies.ToArray())
                            await Strike(choices, Owner, c, e, Hit.Skill(50) with { DestructionGainMultiplier = 1.4m });
                    if (c.U(3)) state.Combo++;
                    if (c.U(5)) state.YotsuhaCharge = Math.Min(50, state.YotsuhaCharge + 5);
                    if (c.U(6)) state.Buff(50, 1);
                    break;
            }
        }
    }

    public override async Task AfterSideTurnEndLate(PlayerChoiceContext choices, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || !participants.Contains(Owner.Creature)) return;
        if (DriveHost.CurrentToken(Owner) == null) await GardenSpirit.Act(choices, Owner);
        else GardenState.LeaveInserted();
    }

    public override async Task AfterCombatVictoryEarly(CombatRoom room)
    {
        var roster = Collection;
        if (roster.Chatter == 3 && Owner.GetRelic<Garden31A>() is { } live)
        {
            live.Live = true;
            PresentationCue.Interject(Owner, Karen, live: true);
        }
        if (roster.Has(Maria) && roster.Cross > 0 && Owner.Creature.IsAlive)
            await CreatureCmd.Heal(Owner.Creature, Owner.Creature.MaxHp * roster.Cross * .03m);
        GardenState.ExtraDp = 0;
        if (Owner.GetRelic<DeflectorProtection>() is { } dp && dp.Dp > dp.MaxDp && !dp.HasOvercapDp) dp.Store(dp.Resources);
    }

    public override Task AfterShuffle(PlayerChoiceContext choices, Player shuffler)
    {
        if (shuffler == Owner) GardenState.FirstWakki = true;
        return Task.CompletedTask;
    }
}

[HarmonyPatch(typeof(DeflectorProtection), "get_" + nameof(DeflectorProtection.MaxDp))]
internal static class GardenMaximum
{
    private static void Postfix(DeflectorProtection __instance, ref int __result)
    {
        if (__instance.IsMutable && __instance.Owner?.Creature.CombatState != null)
            __result = (int)Math.Min(int.MaxValue, (long)__result + State(__instance.Owner).ExtraDp);
    }
}
