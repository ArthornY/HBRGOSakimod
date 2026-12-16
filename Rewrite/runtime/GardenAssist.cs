using MegaCrit.Sts2.Core.Factories;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.CardSelection;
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

internal sealed partial class GardenAction
{
    private Task Create<T>() where T : CardModel => CardPileCmd.AddGeneratedCardToCombat(board.CreateCard<T>(Owner),
        PileType.Hand, Owner);

    private async Task Debuff(Creature target, int strength = 1)
    {
        int rollIndex = Random(strength == 1 ? 4 : 3);
        if (rollIndex is 0 or 3) await Apply<WeakPower>(target, strength);
        if (rollIndex is 1 or 3) await Apply<VulnerablePower>(target, strength);
        if (rollIndex == 2) await Fragile([target], 3, strength);
    }

    private async Task Assist()
    {
        var piles = Owner.PlayerCombatState!;
        Player[] selected = [play.Target?.Player ?? Owner];
        switch (Id)
        {
            case Tomori:
                if (SharedPlay.For(Owner)?.PrepareSong(Values(U(2) ? 3 : 1)) == true)
                    await Create<HighSongHbrgoSaki>();
                if (U(1)) await Energy();
                break;
            case Anon: state.Shield += Values(U(2) ? 2 : 1); break;
            case Soyo: state.EchoLayers++; break;
            case Yuki:
                await Fragile(Enemies, Values(3));
                if (U(0) || U(3))
                    foreach (var enemy in Enemies)
                    {
                        var pool = WorldBattle.For(board);
                        var status = pool.Read(enemy);
                        decimal add = (U(0) && status.BreakTurns > 0 ? 100 : 0) +
                            (U(3) ? 20m * FragilePower.Count(enemy) : 0);
                        decimal baseline = status.Tier == EncounterTier.Normal ? 150 : 300;
                        if (add > 0) pool.Store(enemy, status.ConfigureDestruction(status.DestructionLimit - baseline + add));
                    }
                if (U(1)) foreach (var foe in Enemies) await Remove(foe, 2, PowerType.Buff);
                if (U(4) && Self.Block > 0)
                {
                    state.Permanent += Self.Block;
                    await HostCommands.LoseBlock(choices, Self, Self.Block);
                }
                if (U(6)) state.NextHits += 2;
                break;
            case Megumi:
                if (U(6))
                {
                    await All<VulnerablePower>(2);
                    await Fragile(Enemies, 1, int.MaxValue);
                }
                break;
            case Tama:
                Shell?.Recover(Values(10));
                if (U(2)) await Remove(Self, 1);
                if (U(6)) { state.Eye = true; state.TurnUp += 35; }
                break;
            case Tsukasa: state.Permanent += Values(20); break;
            case Erika:
                if (U(1)) state.Failsafe = true;
                if (U(2)) state.Amulets++;
                if (U(5)) foreach (var p in Allies) State(p).Permanent += 10;
                if (U(6) && await card.Select(choices, piles.DiscardPile.Cards) is { } saved)
                    await CardPileCmd.Add(saved, PileType.Hand);
                break;
            case Kozue:
                if (U(2)) foreach (var p in Allies) await PlayerCmd.GainEnergy(1, p);
                if (U(4)) { Morale(Owner, 1); Drive(Owner, 15); }
                if (await GardenSpirit.Call(choices, card, board) && U(3)) await Fragile(Enemies, 3, 2);
                break;
            case Seika:
                foreach (var p in U(2) ? Allies : selected)
                {
                    State(p).Buff(Values(card.FreshStrength()), 2);
                    if (U(3)) { State(p).TurnUp += 35; Recover(p, 5); }
                }
                if (U(1)) foreach (var enemy in Enemies) await Debuff(enemy);
                if (U(5)) Morale(Owner, 1);
                break;
            case Miko:
                Creature[] subjects = U(1) ? Enemies : Target != null ? [Target] : [];
                foreach (var target in subjects)
                    await Apply<VulnerablePower>(target, Values(2 + Math.Min(state.Used(Id), 2)));
                if (U(2)) await Remove(Self, 1);
                if (U(4)) await Fragile(subjects);
                if (U(5)) state.Grow(Id);
                if (U(6) && initial.First)
                    await PotionCmd.TryToProcure(PotionFactory.CreateRandomPotionInCombat(Owner, Owner.RunState.Rng.Niche), Owner);
                break;
            case Seira:
                bool doubleRecovery = U(1) && roll?.Best.Score >= 48;
                int amount = (15 + (U(5) ? 10 * Team(Owner).Bonds : 0)) * (doubleRecovery ? 2 : 1);
                foreach (var target in Recipients)
                {
                    await ChangeDp(choices, target, Values(amount), card, U(4) ? 120 : 100);
                    if (U(2)) Star(target);
                    if (!U(3)) continue;
                    SupportAttack(target, 30, 1);
                    if (target.Player is { } p) Protect(p, 30, 2);
                    else Aid(target).Guard = 2;
                }
                if (doubleRecovery) await Draw();
                if (U(6)) await All<WeakPower>(2);
                break;
            case Iroha:
                var attacks = piles.Hand.Cards.Where(c => c.Type == CardType.Attack).ToArray();
                if (attacks.Length == 0) state.PendingPaint += U(1) ? 1 : 2;
                else
                {
                    if (!U(1) && await card.Select(choices, attacks) is { } paint) attacks = [paint];
                    foreach (var c in attacks) state.Paint[c] = state.Paint.GetValueOrDefault(c) + (U(1) ? 1 : 2);
                }
                if (U(3) && initial.First) Drive(Owner, 30);
                break;
            case Risa:
                foreach (var recipient in U(1) ? Recipients : [Chosen])
                {
                    if (U(4) && await Remove(recipient, 3) > 0)
                    {
                        if (recipient.Player is { } p) State(p).Eye = true;
                        else Aid(recipient).Eye = true;
                    }
                    await ChangeDp(choices, recipient, Values(U(1) ? 30 : 20), card, U(2) ? 120 : 100);
                }
                if (U(3)) foreach (var p in Allies) Morale(p, 2);
                if (U(6)) await All<WeakPower>(2);
                break;
            case Ichiko:
                foreach (var p in U(0) ? Allies : new[] { Owner })
                {
                    Protect(p, 50, U(0) ? 2 : 1);
                    if (U(0)) State(p).Buff(65, 1);
                }
                if (U(1) && initial.First) { Drive(Owner, 50); await All<VulnerablePower>(2); }
                if (U(3)) { Drive(Owner, -50); await Energy(2); }
                if (U(4)) await Fragile(Enemies, 3, 2);
                if (U(6)) Protect(Owner, 15, 2);
                var sisters = piles.DrawPile.Cards.OfType<GardenCard>().Where(c => c.Entry.BelongsTo(Squad.E31));
                if (await card.Select(choices, sisters) is { } sister) await CardPileCmd.Add(sister, PileType.Hand);
                else await Draw();
                break;
            case Mua:
                if (U(3)) { await Energy(); await Draw(); }
                break;
            case Miya:
                if (U(5)) { await Attack(false); await All<VulnerablePower>(2); state.HealLock = true; }
                break;
            case Chie: await Dress(); break;
            case Mion: await Fetch(); break;
            case Shiki:
                await Orchestra();
                break;
            case Chiroru: if (U(1)) await Attack(false, true); break;
            case Maria:
                Spend(Owner, 15, false);
                state.Faith += 2;
                if (U(1) && Allies.Where(p => p.GetRelic<DeflectorProtection>() != null)
                    .MinBy(p => p.GetRelic<DeflectorProtection>()!.Dp) is { } low) Recover(low, 10);
                if (U(2)) await Attack(false, true);
                foreach (var p in Allies)
                {
                    if (initial.First) State(p).TurnUp += 5 * Math.Min(state.Faith, 10);
                    if (U(3) && p.Creature.HasPower<WeakPower>()) await PowerCmd.Remove<WeakPower>(p.Creature);
                    if (U(5)) State(p).Faith++;
                }
                break;
            case Vritika:
                await All<WeakPower>(U(2) ? 2 : 1);
                if (U(1)) await Attack(false);
                if (U(3)) Protect(Owner, 30, 1);
                state.Sequence = Random(8);
                state.Step = 0;
                PresentationCue.Sequence(Owner, state.Sequence);
                break;
            case Yingxia:
                if (U(2))
                {
                    await Attack(false, true);
                    foreach (var target in touched.Where(e => e.IsAlive)) await Apply<VulnerablePower>(target, 1);
                }
                if (U(3)) await All<VulnerablePower>(1);
                await Formation();
                break;
            case Nanami:
                await Boost();
                break;
        }
    }

    private async Task Fetch()
    {
        var piles = Owner.PlayerCombatState!;
        if (U(2)) await Energy();
        if (U(4) && initial.First) foreach (var p in Allies) Recover(p, 15, 150);
        if (U(6)) { await Attack(false); Shell?.Recover(drained * .3m); }
        var take = piles.DrawPile.Cards.Concat(piles.DiscardPile.Cards).OfType<GardenCard>().Where(c => c.Actor == Kanata).ToArray();
        bool free = U(5) && take.Length > 0;
        var choice = free ? take[Random(take.Length)] : await card.Select(choices, piles.DrawPile.Cards
            .Concat(U(3) ? piles.DiscardPile.Cards : []));
        if (choice == null) return;
        if (!choice.EnergyCost.CostsX && !choice.Keywords.Contains(CardKeyword.Unplayable))
        {
            if (free) choice.EnergyCost.SetThisTurn(0);
            else choice.EnergyCost.AddThisTurn(-1);
        }
        if (U(1)) state.Fetched[choice] = Math.Min(2, state.Fetched.GetValueOrDefault(choice) + 1);
        await CardPileCmd.Add(choice, PileType.Hand);
    }

    private async Task Dress()
    {
        var piles = Owner.PlayerCombatState!;
        bool Eligible(GardenCard c) => c != card && state.Proposals.GetValueOrDefault(c) >= 0 && !state.Dressed.ContainsKey(c);
        var options = piles.Hand.Cards.OfType<GardenCard>().Where(Eligible).ToArray();
        var changed = options.Where(c => U(3) && c.Rita >= 50).ToList();
        if (changed.Count == 0)
        {
            if (options.Length == 0) options = piles.DrawPile.Cards.OfType<GardenCard>().Where(Eligible).ToArray();
            if (await card.Select(choices, options) is not GardenCard selected) return;
            changed.Add(selected);
        }
        if (U(1)) foreach (var p in Allies) State(p).Buff(75, 1);
        foreach (var c in changed)
        {
            if (c.Rita == 0) c.Rita = Random(100) + 1;
            if (U(4) && c.Rita < 70) c.Rita = Math.Min(c.Rita + 10, 70);
            if (c.DeckVersion is GardenCard original) original.Rita = c.Rita;
            state.Dressed[c] = Random(100) + 1 > 100 - c.Rita;
        }
        if (U(5) && changed.Any(c => c.Rita >= 80)) await All<WeakPower>(1);
    }

    private async Task Formation()
    {
        int crane = U(1) ? 60 : 50, scale = U(1) ? 40 : 35, square = U(1) ? 40 : 30;
        var entries = new List<GardenOption>
        {
            new(0, "鹤翼阵", $"全队下次攻击提高{crane}%" + (U(5) ? "，获得连击（小）" : "")),
            new(1, "鱼鳞阵", $"全队下次攻击提高{scale}%"),
            new(2, "方阵", $"全队本回合防御提高{square}%")
        };
        if (U(4)) entries.Add(new(3, "再生之阵", "之后两个回合开始时，全队回复最大DP的5%"));
        for (int i = 0; i < (U(6) ? 2 : 1); i++)
        {
            int id = await Choose(Owner, "选择阵形", entries, true) ?? entries[0].Id;
            entries.RemoveAll(item => item.Id == id);
            foreach (var p in Allies)
                switch (id)
                {
                    case 0: State(p).Buff(crane, 1); if (U(5)) State(p).Combo++; break;
                    case 1: State(p).Buff(scale, 1); break;
                    case 2: Protect(p, square, 1); break;
                    case 3: State(p).FormationTurns = 3; break;
                }
        }
    }
}
