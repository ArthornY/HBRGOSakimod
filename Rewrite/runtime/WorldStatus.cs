using System.Runtime.CompilerServices;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using STS2RitsuLib;

namespace HBRGOSakiMod.Runtime;

internal static class WorldStatus
{
    internal static void Register()
    {
        var content = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        content.RegisterPower<StormTimer>();
        content.RegisterPower<StormGuard>();
        content.RegisterPower<Imprison>();
        content.RegisterPower<Bind>();
        content.RegisterPower<Stun>();
        content.RegisterPower<WisdomLoss>();
        content.RegisterPower<SpiritLoss>();
        content.RegisterPower<Virus>();
        content.RegisterPower<ShieldErosion>();
        content.RegisterPower<ContinuousDamage>();
        content.RegisterPower<Illusion>();
        content.RegisterPower<Confusion>();
        content.RegisterPower<SkullFeatherTurnPenalty>();
    }

    internal static int Block(string name, bool hard) => name switch
    {
        "P2_SPATIAL_DOMINATION" => 20,
        "STEEL_SHIELD" => hard ? 18 : 15,
        _ => 30
    };

    internal static int Buff(string name, bool hard) => name switch
    {
        "WEAKENING_END_1" or "WEAKENING_END_2" => 3,
        "P1_HIGH_ATTACK_BOOST" or "P1_LOW_ATTACK_BOOST" or "P2_ATTACK_UP" => 2,
        "ATTACK_UP" => hard ? 3 : 2,
        _ => 1
    };

    internal static decimal Track(Creature target) => (decimal)target.CurrentHp +
        (target.Player?.GetRelic<DeflectorProtection>()?.Dp ?? 0);
    internal static bool Passed(Creature target, decimal previous) => Track(target) < previous;

    internal static Task Drain(PlayerChoiceContext context, Creature target, Creature? source, decimal share)
    {
        var maximum = target.Player?.GetRelic<DeflectorProtection>()?.MaxDp ?? 0;
        return maximum <= 0 || share <= 0 ? Task.CompletedTask :
            DrainAmount(context,target,source,Math.Max(1,decimal.Floor(maximum * share)));
    }

    internal static async Task DrainAmount(PlayerChoiceContext context, Creature target, Creature? source, decimal units,
        bool breakStatus = true)
    {
        var player = target.Player;
        if (player?.GetRelic<DeflectorProtection>() is not { Dp: > 0 } shield || units <= 0) return;
        var before = shield.Resources;
        var loss = before.TakeHit(new Hit(units)
            { Route = HitRoute.DpOnly, Kind = HitKind.Fixed });
        shield.Store(loss.After);
        if (!loss.BrokeDp || !breakStatus) return;
        StarterHost.ClearCharge(player);
        await PowerCmd.Apply<WeakPower>(context,target,1,source,null);
        await PowerCmd.Apply<VulnerablePower>(context,target,1,source,null);
    }

    // Counters belong to a monster and target pair. An attack against a party
    // must give everyone the same phase, independent of iteration order.
    private static readonly ConditionalWeakTable<Creature,HashSet<(Creature,string)>> Alternate = new();
    private static bool First(Creature source, Creature target, string attack)
    {
        var flips = Alternate.GetOrCreateValue(source);
        if (flips.Add((target,attack))) return true;
        flips.Remove((target,attack));
        return false;
    }

    internal static Task Debuff(PlayerChoiceContext context, string name, Creature from, Creature to) =>
        Debuff(context,name,from,to,true);

    internal static async Task Debuff(PlayerChoiceContext context, string name, Creature from, Creature to, bool passed)
    {
        if (!to.IsAlive) return;
        bool deadly = AscensionHelper.HasAscension(AscensionLevel.DeadlyEnemies);
        int extra = deadly ? 1 : 0;
        // In HBR battles, control effects on a tracked attack also apply on a
        // fully blocked hit. Plain battles require resource loss.
        bool control = passed || WorldBattle.Enemies(from) != null;
        Task Give<T>(int n) where T : PowerModel => to.IsAlive
            ? PowerCmd.Apply<T>(context,to,n,from,null) : Task.CompletedTask;
        async Task Both(int turns)
        {
            await Give<WeakPower>(turns);
            await Give<VulnerablePower>(turns);
        }
        switch (name)
        {
            case "RAGE_WAVE": await Both(2); break;
            case "DISASTER_SHOT":
            case "CURSE_STAMP": await Both(1); break;
            case "PIERCING_FLASH":
            case "PRISM_RAY":
            case "ROTATION_CUT": await Give<VulnerablePower>(2+extra); break;
            case "RAGE_MAGNUM": await Give<VulnerablePower>(4+extra); break;
            case "DISEASE_PLANT": await Give<WeakPower>(2+extra); break;
            case "FAINTNESS_STORM": await Give<Stun>(1); break;
            case "STRONG_IMPULSE": await Give<SpiritLoss>(2); break;
            case "CREEPY_BALL" when control: await Give<Imprison>(2); break;
            case "LASER_BIND" when control: await Give<Bind>(2); break;
            case "PARALYSIS_BURST" when control: await Give<Stun>(1); break;
            case "EROSION_SLICE" when control && to.Player?.GetRelic<DeflectorProtection>() is { MaxDp: > 0 }: await Give<Virus>(2); break;
            case "CONFUSION_SPIKE" when control: await Give<Confusion>(3); break;
            case "JUDGMENT_RAY":
            case "ILLUSION_SPIN" when control:
                var illusion = (Illusion)ModelDb.Power<Illusion>().ToMutable();
                illusion.Strength = name == "JUDGMENT_RAY" ? 2 : 1;
                await PowerCmd.Apply(context,illusion,to,2,from,null);
                break;
            case "DECEIVE_SHOT": await Give<WisdomLoss>(3); break;
            case "PILLAR_STRIKE" when to.Player?.GetRelic<DeflectorProtection>() is { MaxDp: > 0 }: await Give<ShieldErosion>(4); break;
            case "DESTROY_BASH":
                var poison = (ContinuousDamage)ModelDb.Power<ContinuousDamage>().ToMutable();
                poison.Strength = deadly ? 15 : 10;
                await PowerCmd.Apply(context,poison,to,4,from,null);
                break;
            case "RUIN_BULLET": await Drain(context,to,from,1); break;
            case "DESTRUCTION_RUSH":
            case "DESTRUCTION_BALL":
                if (to.Player?.GetRelic<Overclock>() is { } clock)
                    clock.Drive = clock.Drive.ChangeProgress(deadly ? -10 : -5);
                break;
            case "MIRAGE_PULSE": await Give<Imprison>(2); await Both(4+extra); break;
            case "POUR_DEATH":
            case "P2_RANDOM_POUR_DEATH": await Give<FrailPower>(2); break;
            case "INVITATION_DEATH":
                await Give<StrengthPower>(-1);
                if (to.IsAlive && to.Player != null)
                    await CardPileCmd.AddToCombatAndPreview<Dazed>(to,PileType.Draw,3,to.Player,CardPilePosition.Random);
                break;
            case "THORN_SPEAR":
            case "P3_SECOND_THORN_SPEAR": await Give<DexterityPower>(-1); break;
            case "DEATH_SPEAR":
                if (to.GetPower<IntangiblePower>() is { } intangible) await PowerCmd.Remove(intangible);
                if (to.GetPower<BufferPower>() is { } buffer) await PowerCmd.Remove(buffer);
                break;
            case "DELTA_SCRAPE": await Give<WeakPower>(2); break;
            case "BLOOD_FALL": await Give<VulnerablePower>(3); break;
            case "DISAPPEAR_RAY": await Both(2); break;
            case "P1_FROZEN_BEAM": await Give<FrailPower>(4); break;
            case "P1_DEATH_CANNON": await Give<StrengthPower>(-2); await Give<DexterityPower>(-2); break;
            case "P1_ANGER_STRIKE":
                var cap = to.Player?.GetRelic<DeflectorProtection>()?.MaxDp ?? 0;
                await DrainAmount(context,to,from,decimal.Ceiling(cap * (deadly ? .5m : .4m)),breakStatus:false);
                await Give<SkullFeatherTurnPenalty>(1);
                break;
            case "P1_FRENZY_STRIKE": await Give<SkullFeatherTurnPenalty>(1); break;
            case "P1_DOOM_THORN": await Give<WeakPower>(4); break;
            case "P2_ABSOLUTE_TEMPERATURE": await Give<PoisonPower>(20); break;
            case "P2_FREEZING_HELL": await Give<SkullFeatherTurnPenalty>(3); break;
            case "P2_TENTACLES_SCISSOR": await Give<FrailPower>(5); break;
            case "LINGXIAO_HAMMER":
                if (First(from,to,name)) await Give<FrailPower>(2);
                else await Give<DexterityPower>(-1);
                break;
            case "FOCUSED_BREAKTHROUGH":
                if (First(from,to,name)) await Give<VulnerablePower>(2);
                else await Give<StrengthPower>(-1);
                break;
        }
    }
}
