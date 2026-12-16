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
    private async Task BeforeStrike()
    {
        switch (Id)
        {
            case Ruka when U(5): state.Eye = true; break;
            case Karen when U(1): foreach (var p in Allies) State(p).TurnUp += 35; break;
            case Byakko:
                if (U(1)) await Apply<VulnerablePower>(Self, 1);
                if (U(4)) await All<VulnerablePower>(1);
                if (U(5)) Morale(Owner, 1);
                break;
            case Ichigo:
                if (U(2)) { state.Buff(30, 1); state.Combo++; }
                if (U(3)) { state.Combo += 3; state.DelayEnergy++; }
                break;
            case Wakki when U(4): await All<VulnerablePower>(1); await All<WeakPower>(1); break;
            case Yayoi:
                if (U(2)) foreach (var target in Enemies) await Remove(target, 1, PowerType.Buff);
                if (U(6) && initial.First && Target != null) await Apply<VulnerablePower>(Target, 2);
                break;
            case Adelheid when U(1): state.Combo += 2; break;
            case Misato when U(3) && initial.Overdrive: state.Combo += 3; break;
            case Fubuki:
                Spend(Owner, U(0) ? 5 : 10);
                if (U(4) && Shell is { MaxDp: > 0 } dp)
                {
                    int lost = dp.Dp / 2;
                    dp.Store(dp.Resources.SpendDp(lost));
                    Drive(Owner, (int)(lost * 200m / dp.MaxDp));
                }
                break;
            case Akari:
                if (U(2)) state.Buff(65, 1);
                if (U(6)) { state.Combo += 3; await Apply<VulnerablePower>(Self, 1); }
                break;
            case Aina:
                if (U(2)) await Fragile(Enemies);
                if (U(3)) Drive(Owner, 50);
                break;
            case Nina when U(2): state.Combo += 2; break;
            case Minori:
                if (U(1)) state.DelayEnergy++;
                if (U(3)) Drive(Owner, -50);
                foreach (var p in Allies)
                {
                    if (U(2) && !state.ThisTurn.Contains(Id)) State(p).Eye = true;
                    if (U(3)) State(p).Buff(30, 1);
                    if (U(6) && !state.ThisTurn.Contains(Id)) Morale(p, 1);
                }
                break;
            case Isuzu when U(4):
                foreach (var power in Self.Powers.Where(p => p.Id.Entry.Contains("BIND") || p.Id.Entry.Contains("SEAL")).ToArray())
                    await PowerCmd.Remove(power);
                break;
            case Yuina:
                if (U(1)) state.Buff(30, 1);
                if (U(2)) foreach (var p in Allies) State(p).TurnUp += 30;
                break;
            case Hisame:
                if (U(1) && Enemies.Any(e => Preview(Owner, card, e).Cancer)) state.Eye = true;
                if (U(4)) await All<WeakPower>(1);
                break;
            case Kanata:
                if (U(3)) await All<VulnerablePower>(1);
                foreach (var p in Allies)
                {
                    if (U(4)) State(p).Eye = true;
                    if (U(6)) Morale(p, 2);
                }
                break;
            case Inori:
                if (U(2)) state.Buff(75, 1);
                if (U(3)) state.Buff(20, 1);
                break;
            case Maki when U(2): await All<VulnerablePower>(1); break;
            case Carol:
                if (U(3)) state.Eye = true;
                if (U(5) && initial.AnyBroken) state.TurnUp += 5;
                break;
            case Irene:
                if (U(1)) { state.Buff(15, 1); state.Combo += 3; }
                if (U(5)) state.Buff(55, 1);
                break;
            case Charlotta when U(3) && state.Vows.Add(card): state.Permanent += 10; break;
        }
    }

    private async Task AfterStrike()
    {
        switch (Id)
        {
            case Taki:
                for (int i = 0; i < (U(4) ? 2 : 1); i++)
                    await CreatureCmd.GainBlock(Self, 10 * (roll?.Bonus.DamageAndBlock ?? 1), ValueProp.Move, play);
                if (U(1)) await Apply<DexterityPower>(Self, 1);
                if (U(2) && initial.First) SetPile?.Invoke(play, PileType.Hand);
                if (U(3)) await Draw(2);
                if (U(5)) state.BlockBonus = true;
                break;
            case Rana when U(1) && initial.First: Recover(Owner, 10); break;
            case Ruka:
                foreach (var p in Allies)
                {
                    var team = State(p);
                    if (U(1)) team.Vitality += 5;
                    if (U(2))
                    {
                        if (team.Vitality > 0) team.DoubleHits = true;
                        else team.NextHits++;
                    }
                }
                if (U(3)) state.Combo += 2;
                if (U(6)) state.TurnUp += 35;
                break;
            case Member.TezukaSaki:
                if (U(1)) foreach (var enemy in touched.Where(e => e.IsAlive)) await Apply<StrengthPower>(enemy, -2);
                if (U(2)) await Fragile(touched, 2);
                if (initial.DpRatio == 0 && U(4))
                {
                    Drive(Owner, 15);
                    await Remove(Self, int.MaxValue);
                    if (play.IsFirstInSeries) await Energy(play.Resources.EnergySpent);
                }
                if (initial.DpRatio == 0 && U(6)) state.Permanent += 30;
                break;
            case Byakko when U(2): await Apply<VulnerablePower>(Self, 1); break;
            case Ichigo:
                if (U(4)) state.Grow(Id, touched.Count);
                if (U(6)) Morale(Owner, kills);
                break;
            case Sumomo:
                if (U(2)) Morale(Owner, kills);
                if (U(6) && kills > 0) SetPile?.Invoke(play, PileType.Hand);
                break;
            case Wakki: state.FirstWakki = false; state.WakkiBonus = true; break;
            case Yayoi when U(4): await Transfer(Owner, Squad.C31, Id); break;
            case Adelheid:
                if (U(3)) await All<WeakPower>(1);
                if (U(4) && initial.First) { await Energy(); await Draw(2); }
                if (U(6)) state.Growth.Remove(Id);
                break;
            case Misato:
                state.Buff(U(1) ? 75 : 35, 1);
                if (U(4) && state.Turn == 1 && !initial.Overdrive) await Energy();
                if (U(5)) await All<VulnerablePower>(1);
                break;
            case Fubuki:
                await All<VulnerablePower>((U(2) ? 2 : 1) + (U(3) ? 1 : 0));
                if (U(3)) await All<WeakPower>(1);
                if (U(5)) Shell?.Recover(drained * .3m);
                break;
            case Akari: Drive(Owner, U(3) && broke ? 60 : 10); break;
            case Aina:
                await All<VulnerablePower>(U(4) && initial.First || U(5) && initial.AnyBroken ? 2 : 1);
                if (U(4) && initial.First) state.HealLock = true;
                break;
            case Nina:
                if (U(1)) Shell?.Recover(drained * .3m);
                if (U(3)) state.DoubleDestruction = true;
                break;
            case Minori when U(5): await Draw(); break;
            case Isuzu:
                if (U(1)) await All<VulnerablePower>(1);
                if (U(2)) await Fragile(Enemies);
                if (U(5) && RandomTarget() is { } chosen) await Debuff(chosen, 2);
                break;
            case Yuina when U(4) && Random(100) >= 50: await Energy(); break;
            case Monaka:
                if (U(2) && initial.Belief >= 5) state.Faith -= 5;
                if (U(1)) state.Faith += touched.Count;
                if (U(3)) await All<VulnerablePower>(1);
                if (U(4)) Protect(Owner, 30, 1);
                if (U(6) && initial.Belief >= 10)
                {
                    state.Faith = 0;
                    if (!Allies.Any(p => Knows(p, Satomi, 6)))
                        foreach (var p in Allies) await HostCommands.Damage(choices, p.Creature,
                            p.Creature.MaxHp * (Knows(Owner, Hisame, 5) ? .125m : .25m), ValueProp.Unpowered, Self, card);
                }
                break;
            case Satomi:
                if (U(1) && initial.Broken) await Apply<VulnerablePower>(Self, 1);
                if (U(2) && kills > 0) foreach (var p in Allies) Morale(p, kills);
                if (U(3) && kills > 0 && state.Harvested.Add(card))
                {
                    SetPile?.Invoke(play, PileType.Hand);
                }
                if (kills > 0 || broke) await Rice(card);
                break;
            case Hisame:
                if (U(2) && cancer) Drive(Owner, 15);
                if (U(3) && broke && !state.HisamePaid) { state.HisamePaid = true; await Energy(); }
                if (U(4)) foreach (var e in Enemies.Where(e => Preview(Owner, card, e).Cancer)) await Apply<VulnerablePower>(e, 1);
                if (U(6)) state.Grow(Id);
                break;
            case Kanata:
                if (U(4)) foreach (var p in Allies) State(p).Combo += 2;
                if (U(5) && !state.MionReturned &&
                    Owner.PlayerCombatState?.ExhaustPile.Cards.OfType<GardenCard>().FirstOrDefault(c => c.Actor == Mion) is { } mion)
                {
                    state.MionReturned = true;
                    await CardPileCmd.Add(mion, PileType.Hand);
                }
                break;
            case Inori:
                foreach (var foe in Enemies.Where(e => (U(5) || touched.Contains(e)) &&
                    e.CurrentHp * 100m <= e.MaxHp * (U(1) ? 20m : 10m))) await CreatureCmd.Kill(foe);
                break;
            case Maki:
                if (state.Attacks == 0) state.TurnUp += U(3) ? 50 : 20;
                if (U(4)) state.KeepMemories = true;
                if (U(5)) await Draw();
                break;
            case Carol when U(1): state.Buff(40, 1); break;
            case Charlotta:
                if (U(2)) await Fragile(touched);
                if (U(4) && state.Dolls.Add(card)) await Create<PallasCatDollHbrgoSaki>();
                if (U(6)) state.FutureEnergy++;
                break;
        }
    }
}
