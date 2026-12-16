using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Factories;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.ThirtyA.Song;

namespace HBRGOSakiMod.Runtime;

internal sealed partial class PhantomBattle
{
    internal int RollFlat => Main != null ? (int)Effective.Roll : 0;
    internal async Task Play(PlayerChoiceContext ctx, CardPlay play)
    {
        var card = play.Card;
        if (!Self.IsAlive || card.Owner != owner || SharedPlay.For(owner) is not { } state) return;
        if (state.FateDraw > 0 || card.Id.Entry is "STRENGTH_AMPLIFICATION_HBRGO_SAKI" or "COMMAND_STRIKE_HBRGO_SAKI"
            or "PHANTOM_CHOICE_HBRGO_SAKI" or "HALF_BODY_HBRGO_SAKI" or "ALL_ORDERS_CONFIRMED_HBRGO_SAKI"
            or "DISTANT_PRAYER_HBRGO_SAKI" or "ECSTATIC_CORRIDOR_HBRGO_SAKI")
        {
            await Resolve(ctx, play, RollResult.Disabled.Bonus);
            return;
        }
        var kind = card.Type switch
        {
            CardType.Power => CardKind.Power, CardType.Attack => CardKind.Attack, _ => CardKind.Skill
        };
        var result = StarterHost.RollPool(play, state, new(kind) { Round = Battle.RoundNumber });
        owner.GetRelic<SoulOfAnchor>()?.Record(card.Id.Entry, result);
        await RewardCatalog.OnRoll(owner, ctx, result);
        await Resolve(ctx, play, result.Bonus);
        await StarterHost.SettlePool(ctx, play, result);
        if (card is JoyfulCaptiveHbrgoSaki && Self.IsAlive) PlayerCmd.EndTurn(owner, false);
    }

    private async Task Resolve(PlayerChoiceContext ctx, CardPlay play, RollBonus roll)
    {
        var card = play.Card;
        bool plus = card.IsUpgraded;
        var target = play.Target;
        var hand = owner.PlayerCombatState!;
        async Task Guard(int raw)
        {
            if (raw > 0) await CreatureCmd.GainBlock(Self,
                decimal.Round(raw * roll.DamageAndBlock, MidpointRounding.AwayFromZero), ValueProp.Move, play);
        }
        async Task<decimal> AttackWith(decimal raw, int hits = 1)
        {
            decimal total = 0;
            if (hits > 0) hits += GardenContent.AdditionalHits(play);
            Creature[] receivers = card.TargetType == TargetType.AllEnemies ? Battle.HittableEnemies.ToArray()
                : target is { IsEnemy:true } ? [target] : [];
            for (int i = 0; i < hits; i++)
            foreach (var enemy in receivers)
            {
                if (!enemy.IsHittable || !Self.IsAlive || enemy.CombatState != Battle) continue;
                var hit = new Hit(raw)
                {
                    AttackPercent = ownerDamage + (Main == null && Power(LetMeBearIt) > 0 ? inheritDamage : 0),
                    FinalMultiplier = roll.DamageAndBlock * DriveHost.DamageFactor(owner)
                };
                total += (await WorldBattle.Hit(ctx, owner, card, enemy, Modifiers(Self, enemy, card, hit))).Settled;
            }
            return total;
        }
        async Task Bleed(int amount)
        {
            if (Main is { } unit)
                await HostCommands.Damage(ctx, unit, amount, ValueProp.Unpowered | ValueProp.Unblockable, Self, card);
        }

        if (card is StrikeHbrgoSaki) { await AttackWith(plus ? 9 : 6); return; }
        if (card is DefendHbrgoSaki) { await Guard(plus ? 8 : 5); return; }
        if (card is not PhantomCard song) return;
        var score = song.Sheet;
        var id = score.Id;
        int Raw(string key) => score.Value(key, plus);
        int Read(string key) => roll.AmplifyCount(Raw(key));
        if (score.Kind == Group.Power)
        {
            int amount = id switch
            {
                ProofThroughPain or MemoryReflux or RefuseToLeave or SilentOffering or AwaitingReturn or InMyName
                    or UnbrokenRemnant or PainResonance or PainOfHellfire or EcstaticCorridor => Read(id + "Power"),
                _ => 1
            };
            powers[id] = Power(id) + amount;
            await ShowPower(ctx, song, amount);
            switch (id)
            {
                case UnbrokenRemnant: strengthOnBreak += Read("StrengthPower"); break;
                case TranscendSelf when Main is { } unit:
                    ownerDamage += Attack;
                    await PowerCmd.Apply<StrengthPower>(ctx, Self,
                        unit.GetPowerAmount<StrengthPower>() / Raw("StrengthDivisor"), Self, card);
                    break;
                case EcstaticCorridor: await Accelerate(ctx, amount); break;
                case NowIsTheTimeToReign: Update(active); break;
                case ShadowOfDeath: await Replace(ctx); break;
            }
            return;
        }

        bool quiet = Quiet, mixed = Mixed;
        int hits = id switch
        {
            TogetherAtTheEnd => 1 + Math.Min(3, turnHits),
            PierceTheSilence when mixed => 2,
            BorrowedEdge or ReturnToMe => 2,
            DefyFateStrike => Math.Max(0, play.Resources.EnergyValue),
            _ => 1
        };
        if (id is PainTransmission or PressOnThroughPain or HolyOne or RapidCharging) await Bleed(Raw("HpLoss"));
        if (id is BorrowedEdge or MercyAndCompassion) await ShiftDp(ctx, -Raw("DpLoss"));
        decimal damage = View.Damage(score, plus);
        if (id == ActInYourStead && quiet) damage += Raw("BonusDamage");
        if (id == ShakeTheAbyss) damage = decimal.Floor(IntentTotal / 2);
        decimal dealt = damage > 0 && id != UglyEnding ? await AttackWith(damage, hits) : 0;
        if (Raw("Block") > 0) await Guard(Raw("Block"));
        if (target is { IsEnemy:true, IsAlive:true })
        {
            if (Raw("WeakPower") > 0)
                await PowerCmd.Apply<WeakPower>(ctx, target, Read("WeakPower"), Self, card);
            if (Raw("VulnerablePower") > 0)
                await PowerCmd.Apply<VulnerablePower>(ctx, target, Read("VulnerablePower"), Self, card);
            if (Raw("FragilePower") > 0)
                await FragilePower.Apply(ctx, target, Read("FragilePower"), Self, card);
            if (Raw("FallingContinuallyPower") > 0)
                await PowerCmd.Apply<FallingContinuallyPower>(ctx, target, Read("FallingContinuallyPower"), Self, card);
        }
        if (id != GatherWarmth || consumed)
            if (id != PierceTheSilence || mixed) Charge(Read("ChargePower"));

        switch (id)
        {
            case StrengthAmplification when Main is { } unit:
                await PowerCmd.Apply<VigorPower>(ctx, unit, Read("VigorPower"), Self, card);
                break;
            case CommandStrike or ScorchingImpatience:
            case ActInYourStead when quiet:
                await Act(ctx);
                break;
            case ReturnToMe: bonusDamage += dealt; break;
            case Embrace: await Accelerate(ctx, Read("ReviveReduction")); break;
            case BindingRedemption when target != null:
                if (target == Main)
                {
                    int recovery = Read("Recovery");
                    int shield = Math.Min(recovery, MaximumDp - dp);
                    await ShiftDp(ctx, shield);
                    if (recovery > shield) await CreatureCmd.Heal(target, recovery - shield);
                }
                else if (target.IsEnemy) await PowerCmd.Apply<StrengthPower>(ctx, target, -Read("StrengthPower"), Self, card);
                break;
            case AsIfAtoning or ShakeTheAbyss:
            case AwaitingEcho when quiet:
                await CardPileCmd.Draw(ctx, Read("Cards"), owner); break;
            case JoyfulCaptive: nextDraw += Read("Cards"); break;
            case ReadyToGo: nextEnergy += Read("Energy"); break;
            case Deliberation: await SkillChoice(ctx, plus); break;
            case StandAlone:
                await CardPileCmd.Draw(ctx, Read("Cards"), owner);
                await Accelerate(ctx, 1); break;
            case SoulImpact or LoneAssault: await Accelerate(ctx, 1); break;
            case ChargeUpSlash: nextStrength += Read("ChargeUpSlashNextTurnPower"); break;
            case SacrificialAttack: Update(active.LevelBy(-1)); break;
            case EmberRecovery when Main is { } unit: await CreatureCmd.Heal(unit, Read("Recovery")); break;
            case EchoSlash when target != null && marked.Contains(target): await AttackWith(Raw("ExtraDamage")); break;
            case ShelterTheAfterimage: await ShiftDp(ctx, Read("Recovery")); break;
            case ArcSweep or Sweep: sweep = true; break;
            case ChargeInReserve: nextCharge += Read("ChargeInReserveNextTurnPower"); break;
            case BorrowLifeTogether:
                await CreatureCmd.SetCurrentHp(Self, Math.Max(0, Self.CurrentHp - Raw("HpLoss")));
                await ShiftDp(ctx, MaximumDp - dp);
                break;
            case ScarLedger: book.PhantomDamageTakenCount = 0; break;
            case DefyFateStrike:
                for (int i = 0; i < hits * Raw("PhantomHits") && Main != null; ++i) await Bleed(1);
                break;
            case MadlyInfatuated: await Accelerate(ctx, 100000); break;
            case CoordinatedAttack when !quiet: await Act(ctx, target, Raw("BonusSegments")); break;
            case PuttingOnAirs: shieldInstead = plus ? 7 : 1; break;
            case EntrustToMe: entrust = true; break;
            case CastEverythingAside:
                var discard = hand.Hand.Cards.Where(c => c != card).ToArray();
                await CardCmd.DiscardAndDraw(ctx, discard, discard.Length);
                break;
            case HowRidiculous when target != null && Main is { } unit:
                await PowerCmd.Apply<StrengthPower>(ctx, target, -Read("TargetStrengthLoss"), Self, card);
                await PowerCmd.Apply<StrengthPower>(ctx, unit, Read("PhantomStrength"), Self, card);
                break;
            case AtTheBeginning:
                int award = Xp(Read("Experience"));
                book.Save(book.Entries.Select(e => e.Gain(award)));
                if (active.Serial > 0) Update(active.Gain(award));
                break;
            case HolyOne: await PlayerCmd.GainEnergy(Read("Energy"), owner); break;
            case Restless: await OrderMinions(ctx); break;
            case VisitingPain:
                int loss = dp;
                await ShiftDp(ctx, -loss);
                bonusDamage += loss * 2m;
                break;
            case UglyEnding:
                var minions = Minions;
                await CreatureCmd.Kill(minions, force:true);
                int count = minions.Count(u => !u.IsAlive);
                await AttackWith(damage, count);
                Update(active.Gain(Xp(count * Read("Experience"))) with
                    { ExtraAttack = active.ExtraAttack + count * Read("PermanentDamageBonus") });
                break;
            case TowardTheEnd: copies++; break;
            case FinalSorrow when target is { IsAlive:false, Monster:{ } victim }:
                book.Add(victim, 1, Rank); break;
            case KillKiss when target?.Monster is { } victim: nextFusion.Add(victim); break;
            case WorldThatWillCome when actions >= Raw("RequiredActions"):
                await CreatureCmd.Kill(Battle.HittableEnemies.ToArray(), force:true);
                break;
            case DevoutPrayer: await Fetch(ctx); break;
            case PuzzlePiece:
                var known = book.Known.Select((key, i) => new PhantomEntry(i + 1, key)).ToArray();
                if (await Pick(ctx, known, score) is { } choice)
                    ThirtyABridge.Add(owner, choice.Monster, 1,
                        book.Entries.FirstOrDefault(e => e.Monster == choice.Monster)?.Value ?? 1);
                break;
            case AllThingsInNature:
                var candidates = owner.RunState.Act.AllEncounters.Where(e => e.RoomType == owner.RunState.CurrentRoom?.RoomType)
                    .SelectMany(e => e.AllPossibleMonsters).Where(m => m.ShouldShowInCompendium)
                    .DistinctBy(m => m.Id).OrderBy(m => m.Id.Entry, StringComparer.Ordinal).ToArray();
                if (candidates.Length > 0) book.Add(candidates[owner.RunState.Rng.Niche.NextInt(candidates.Length)],
                    Read("StartingLevel"), Rank);
                break;
            case PitchBlackAllure when Main is { } unit:
                await PowerCmd.Apply<IntangiblePower>(ctx, unit, Read("IntangiblePower"), Self, card);
                break;
            case OverflowingSorrow when Main is { } unit:
                decimal increment = Effective.Level * Read("DamageBonusPerLevel");
                await CreatureCmd.Kill(unit, force:true);
                Update(active with { ExtraAttack = active.ExtraAttack + increment });
                await Accelerate(ctx, 1);
                break;
            case OpenDestiny or DistantPrayer or AlreadyWeightless or Gluttony:
                await Consume(ctx, score, plus); break;
        }
    }
}
