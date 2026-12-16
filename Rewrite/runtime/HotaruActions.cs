using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.Hotaru.Gun;
using static HBRGOSakiMod.Hotaru.Move;
using Context = MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext;

namespace HBRGOSakiMod.Runtime;

internal sealed partial class HotaruCombat
{
    private bool doubleLonging;
    private readonly Firing firing;
    internal bool Preserve(PowerModel power) => power.Owner.IsEnemy && Basic(power) && rhythm[UnfadingScars] > 0;
    internal decimal Outgoing(Creature dealer)
    {
        decimal factor = 1;
        if (dealer.HasPower<WeakPower>() && rhythm[UnfadingScars,"EffectPercent"] > 0)
            factor *= Math.Max(0,1 - rhythm[UnfadingScars,"EffectPercent"] / 300m);
        return factor;
    }

    private Hit Attack(Creature foe, decimal value, decimal factor, CardModel? card, Gun? cannon)
    {
        decimal attack = Run.Permanent + damageBuff + turnBuff + (Trio(foe) ? rhythm[TripleSilence,"Percent"] : 0);
        decimal strength = Self.GetPowerAmount<StrengthPower>();
        if (cannon is { } g)
        {
            if (g == Happiness && Level(g) >= 3) strength *= 2;
            factor *= firing.DamageFactor(g);
            attack += firing.Amplification(g);
        }
        decimal weak = Self.GetPower<WeakPower>()?.ModifyDamageMultiplicative(
            foe, value + strength, ValueProp.Move, Self, card) ?? 1;
        decimal vulnerable = foe.GetPower<VulnerablePower>()?.ModifyDamageMultiplicative(
            foe, value + strength, ValueProp.Move, Self, card) ?? (Vulnerable(foe) ? 1.5m : 1);
        decimal scars = rhythm[UnfadingScars,"EffectPercent"] / 100m;
        if (vulnerable > 1) vulnerable += (vulnerable - 1) * scars;
        var prior = board.Read(foe);
        var hit = new Hit(value)
        {
            AttackPercent = attack,
            FinalMultiplier = factor * DriveHost.DamageFactor(owner) * firing.ContestFactor(foe.Powers.OfType<HotaruContest>().Sum(p => p.Amount),cannon),
            DestructionThroughDp = Level(Absolution) >= 6,
            DestructionGainMultiplier = cannon == Contest ? 2 : 1,
            DefenseDownPercent = scars * FragilePower.ModifyHit(foe,new Hit(0),prior.BreakTurns > 0).DefenseDownPercent
        }.WithNativeModifiers(strength,weak,vulnerable);
        if (cannon != null && value + strength > 0 && hit.FinalMultiplier > 0 && hit.Preview(prior) < 1)
            return new Hit(1) { Kind = HitKind.Fixed };
        return hit;
    }

    internal decimal Preview(Gun gun, Phase phase)
    {
        var plan = wing.Plan(gun,phase,Run);
        if (gun == Endgame && plan.Hits == 0) plan = wing.Plan(gun,Phase.Start,Run);
        if (plan.Hits == 0 || Enemies.FirstOrDefault() is not { } foe) return 0;
        var hit = Attack(foe,Base(gun,plan,foe),1,null,gun);
        var prior = board.Read(foe);
        return FragilePower.ModifyHit(foe,hit,prior.BreakTurns > 0).Preview(prior);
    }

    private decimal Base(Gun gun, Intent intent, Creature target) =>
        firing.BaseDamage(gun,intent,Debuffs(target),FragilePower.Count(target),target.GetPowerAmount<DoomPower>());

    private async Task<decimal> Damage(Context ctx, Creature target, decimal amount, decimal factor, CardModel? source,
        Gun? gun = null, bool fired = false, bool trigger = true)
    {
        if (!Fighting || !target.IsAlive || target.CombatState != battle) return 0;
        decimal cap = board.Read(target).MaxDp;
        var result = await WorldBattle.Hit(ctx,owner,source,target,Attack(target,amount,factor,source,gun));
        decimal loss = result.HpDamage + result.DpDamage;
        if (loss <= 0 || gun is not { } g) return loss;
        firing.Settled(g,loss,fired);
        if (Level(Longing) >= 5) await DodgePower.Give(ctx,Self,doubleLonging ? 2 : 1,Self,source);
        if (Run.Sign > 0 && Run.Lost(Contest)) turnBuff += loss;
        if (Run.Fate(Coffin) == Retirement.Redemption && rhythm[MyCoffin] > 0)
        {
            int before = Self.Block;
            await Block(decimal.Floor(loss * rhythm[MyCoffin,"RedemptionPercent"] / 100));
            await Apply<DoomPower>(ctx,target,Self.Block - before,source);
        }
        if (g == Endgame && Run.Sign < 0)
        {
            if (Run.Lost(Coffin)) await Block(decimal.Floor(loss * .05m));
            if (Run.Lost(Contest) && result.DpDamage >= 4 && target.IsAlive)
                await Direct(ctx,target,result.DpDamage / 4m,source);
        }
        if (!target.IsAlive) return loss;
        if (g == Absolution && Level(g) >= 3) await Apply<DoomPower>(ctx,target,decimal.Floor(loss / 2m),source);
        if (Level(Longing) >= 6) await Missing(ctx,target,doubleLonging ? 2 : 1,source);
        if (g == Contest)
        {
            if (Level(g) >= 1 && result.HpDamage > 0) await FragilePower.Apply(ctx,target,1,Self,source);
            if (trigger && result.DpDamage > 0)
            {
                if (Level(g) >= 2 && target.IsAlive) await Direct(ctx,target,1,source);
                if (Level(g) >= 5) await Damage(ctx,target,cap * .005m,factor,source,g,trigger:false);
            }
        }
        return loss;
    }

    private Task Direct(Context ctx, Creature foe, decimal hp, CardModel? card) =>
        WorldBattle.Hit(ctx,owner,card,foe,new Hit(hp) { Kind = HitKind.Fixed, Route = HitRoute.HpOnly });

    private async Task Increase(Context ctx, Gun g, decimal n, bool growth = false)
    {
        if (n <= 0) return;
        if (!growth) wing[g].AddBase(n);
        firing.Propagate(g,n);
        decimal blast = n * rhythm[Overcharge,"DamagePercent"] / 100m;
        if (blast <= 0) return;
        Gain(rhythm[Overcharge]);
        foreach (var foe in Enemies) await Damage(ctx,foe,blast,1,null,g);
    }

    private async Task Batch(Context ctx, IEnumerable<Gun> guns, Phase phase, CardModel? card = null,
        Creature? target = null, int extra = 0, bool chance = false, int one = 0)
    {
        bool natural = phase is Phase.Start or Phase.End;
        var slots = wing.Schedule(Run,guns.Where(g => Pet(g) != null),phase).ToArray();
        if (natural && slots.Length > 0) firing.Chain(slots.Where(s => !s.Extra).Select(s => s.Gun));
        foreach (var slot in slots)
        {
            var g = slot.Gun;
            if (!Fighting) break;
            if (Pet(g) == null) continue;
            if (!natural || slot.Extra) firing.Chain([g]);
            if (!natural) await Increase(ctx,g,rhythm.Habit(g));
            if (slot.Extra) ExtraActions++;
            acted.Add(g);
            if (!lucky && !natural && Pulse<CheersByTheSea>())
            {
                lucky = true;
                Gain(1);
                await Draw(ctx,1);
            }

            var state = wing[g];
            int trusted = state.PendingRollBonuses.Sum();
            state.PendingRollBonuses.Clear();
            bool qualified = Level(Longing) >= 7 || chance;
            var inherit = !natural ? inherited : null;
            if (inherit != null) inherited = null;
            decimal boost = (1m + (natural ? 0 : rhythm.ActivationPercent) / 100m)
                * (one > 0 && Active.Length == 1 ? 2m : 1m + one / 100m);
            if (g == Longing && doubleLonging) boost *= 2;
            decimal Resolve(CardKind kind)
            {
                if (!qualified && trusted == 0 && inherit == null) return boost;
                var roll = Roll(kind,g.ToString(),false,false,advantage:chance ? 1 : 0,
                    flat:qualified ? 0 : trusted,reuse:inherit);
                if (inherit == null && roll != RollResult.Disabled) RewardCatalog.Queue(owner, roll);
                return boost * Firing.RollFactor(roll.Best,qualified && trusted > 0,chance);
            }

            decimal total = 0;
            if (phase == Phase.Fire && extra > 0)
                await Increase(ctx,g,state.Grow(),true);
            Phase[] order = phase switch
            {
                Phase.Activate => [Phase.Start,Phase.End],
                Phase.Salvo when g == Happiness => [Phase.Fire],
                Phase.Salvo => [Phase.Start,Phase.End],
                _ => [phase]
            };
            foreach (var step in order)
            {
                var plan = wing.Plan(g,step,Run);
                if (phase == Phase.Salvo && plan.Hits == 0) continue;
                if (plan.Growth) await Increase(ctx,g,state.Grow(extra),true);
                if (plan.Block > 0)
                {
                    int copies = g == Coffin && !Run.Lost(g) ? 1 + rhythm[MyCoffin] : 1;
                    for (int i = 0; i < copies && Fighting; i++)
                    {
                        int before = Self.Block;
                        decimal block = firing.Block(g,plan.Block + extra,Self.GetPowerAmount<DexterityPower>(),
                            Enemies.Any(Trio),Resolve(CardKind.Skill));
                        await Block(block);
                        if (copies > 1) await ShieldCrash(ctx,Self.Block - before,rhythm[MyCoffin,"+"] > 0,card);
                    }
                }
                if (plan.Hits > 0 && Fighting)
                {
                    bool aimed = g == Happiness && step == Phase.Fire;
                    decimal multiplier = Resolve(CardKind.Attack);
                    for (int i = 0; i < firing.Hits(g,plan) && Fighting; i++)
                    {
                        Creature[] victims = aimed && Level(g) == 7 ? Enemies :
                            target != null ? target.IsAlive ? [target] : [] : [Enemies[Next(Enemies.Length)]];
                        foreach (var foe in victims)
                        {
                            decimal baseValue = Base(g,plan,foe) + (aimed ? 0 : extra);
                            total += await Damage(ctx,foe,baseValue,multiplier,card,g,aimed);
                        }
                    }
                    if (aimed && phase == Phase.Fire) state.HappinessDamage /= 2;
                }
                if (g == Longing && Level(g) >= 1) await Draw(ctx,doubleLonging ? 2 : 1);
            }
            if (total > 0) await Block(state.PendingReplyBlock);
            else await Draw(ctx,state.PendingReplyDraw);
            state.PendingReplyDraw = 0;
            state.PendingReplyBlock = 0;
            int vulnerable = state.PendingLightVulnerable;
            int fragile = state.PendingLightFragile;
            state.PendingLightVulnerable = state.PendingLightFragile = 0;
            if (vulnerable > 0 || fragile > 0)
                foreach (var foe in Enemies)
                {
                    await Apply<VulnerablePower>(ctx,foe,vulnerable,card);
                    await FragilePower.Apply(ctx,foe,fragile,Self,card);
                }
            await RewardCatalog.Settle(owner, ctx);
            await Increase(ctx,g,rhythm.Beat(g));
            await ResolveCritical(ctx);
        }
    }
}
