using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.Hotaru.Gun;
using static HBRGOSakiMod.Hotaru.Move;
using Context = MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceContext;

namespace HBRGOSakiMod.Runtime;

internal sealed partial class HotaruCombat
{
    internal RollRequest AdjustRoll(RollRequest roll, bool manual)
    {
        var traits = roll.Traits;
        int flat = 0, percent = Run.Rainbow * 30 + (Level(Longing) >= 3 ? 20 : 0) + rhythm.RollPercent;
        if (roll.Kind == CardKind.Attack && Level(Absolution) >= 2 || roll.Kind == CardKind.Skill && Level(Coffin) >= 4)
            percent += 30;
        if (manual && rhythm.Certain > 0)
        {
            traits |= RollTraits.CertainVoice;
            rhythm.Certain--;
        }
        if (2L * Self.CurrentHp < Self.MaxHp) traits |= RollTraits.BelowHalfLife;
        if (roll.Use == RollUse.Play)
        {
            flat = rhythm.Echo + rhythm.Lingering;
            rhythm.Echo = rhythm.Lingering = 0;
        }
        return roll with
        {
            Advantage = roll.Advantage + (Run.Sign != 0 && Run.Lost(Longing) ? 1 : 0),
            Traits = traits,
            Modifiers = [.. roll.Modifiers, new("Hotaru", percent), new("Echo", flat, ModifierType.Echo)]
        };
    }

    internal async Task SettleShared(Context ctx, bool critical)
    {
        if (critical && !resolvingCritical) queuedCritical++;
        await ResolveCritical(ctx);
        await SyncCharge(ctx);
    }

    private RollResult Roll(CardKind kind, string key, bool card, bool manual, int spent = 0, int advantage = 0,
        int flat = 0, Die? reuse = null)
    {
        var shared = SharedPlay.For(owner);
        if (shared?.FateDraw > 0) return RollResult.Disabled;
        var prepared = AdjustRoll(new RollRequest(kind)
        {
            Round = battle.RoundNumber, EnergySpent = spent, Charge = Charge,
            Advantage = advantage + (owner.GetRelic<GuideLittleHand>() is { Available: true } ? 1 : 0),
            Use = card ? RollUse.Play : RollUse.Cannon, Inherited = reuse,
            Modifiers = [new("Garden", GardenContent.RollBonus(owner)), new("Trusted", flat, ModifierType.Echo),
                .. EquipmentContent.Roll(owner,kind switch
                {
                    CardKind.Skill => CardType.Skill, CardKind.Power => CardType.Power, _ => CardType.Attack
                })]
        }, manual);
        var score = dice.Roll(card && shared != null ? shared.Prepare(prepared) : prepared);
        owner.GetRelic<SoulOfAnchor>()?.Record(key,score);
        if (score.Best.Critical && reuse == null)
        {
            if (Manual != null) Manual.Senses = Manual.Senses.Queue();
            if (!resolvingCritical) queuedCritical++;
        }
        return score;
    }

    private async Task ResolveCritical(Context ctx)
    {
        if (resolvingCritical) return;
        resolvingCritical = true;
        try
        {
            while (queuedCritical > 0)
            {
                queuedCritical--;
                Charge /= 2;
                var options = Active;
                if (!Fighting || options.Length == 0) continue;
                var selected = Wing.Pick(options,2,Next);
                foreach (var gun in selected) wing.Gain(gun,Run);
                Gun? gift = null;
                if (Pulse<GiftFromAbove>())
                {
                    var remaining = options.Except(selected).ToArray();
                    gift = remaining.Length == 0 ? options[Next(options.Length)] : remaining[Next(remaining.Length)];
                }
                await Batch(ctx,selected,Phase.Activate);
                if (gift is { } other) await Batch(ctx,[other],Phase.Activate);
            }
        }
        finally { resolvingCritical = false; }
    }

    internal async Task Play(Context ctx, CardPlay play, HotaruCard card)
    {
        if (!Alive || card.Owner != owner || card.Rule.Id == CannonChoiceToken) return;
        var rule = card.Rule;
        var id = rule.Id;
        bool manual = !play.IsAutoPlay && play.IsFirstInSeries;
        var roll = Roll(rule.Kind,rule.Key,true,manual,manual ? play.Resources.EnergySpent : 0);
        if (roll != RollResult.Disabled) await RewardCatalog.OnRoll(owner, ctx, roll);
        if (manual && roll.Best.Critical && !inheritedThisTurn && rhythm[InheritAnswer] > 0)
        {
            inheritedThisTurn = true;
            inherited = roll.Best;
        }
        var rewards = manual ? rhythm.Manual(rule.Kind,roll.Best,Run.Fate(Happiness) == Retirement.Sacrifice,rule.X) : default;
        await Execute(ctx,play,card,roll,manual);
        await ResolveCritical(ctx);
        Gain(rewards.Charge);
        await Draw(ctx, rewards.Draw + roll.Bonus.Draw);
        await Energy(rewards.Energy + roll.Bonus.Energy);
        await Block(rewards.Block);
        await RandomShots(ctx,rewards.RandomShots);
        if (rewards.GiveRepeats > 0 && await Choose(ctx) is { } gun) await Load(gun,rewards.GiveRepeats);
        await roll.Fragments.ResolveAsync(() => Fighting,
            async n => await HostCommands.Damage(ctx,Self,n,ValueProp.Unpowered,Self,null),
            async n => { foreach (var target in Enemies) await FragilePower.Apply(ctx,target,n,Self,card); },
            async n => await Draw(ctx,n));
        await SyncCharge(ctx);
    }

    private async Task Execute(Context ctx, CardPlay play, HotaruCard card, RollResult roll, bool manual)
    {
        var rule = card.Rule;
        var id = rule.Id;
        if (rule.Kind == CardKind.Power)
        {
            HotaruAbility power = id switch
            {
                Overcharge => (HotaruAbility)ModelDb.Power<HotaruOverchargePower>().ToMutable(),
                MyHappiness => (HotaruAbility)ModelDb.Power<HotaruMyHappinessPower>().ToMutable(),
                MyCoffin => (HotaruAbility)ModelDb.Power<HotaruMyCoffinPower>().ToMutable(),
                MyIndulgence => (HotaruAbility)ModelDb.Power<HotaruMyIndulgencePower>().ToMutable(),
                ConvergingFragments => (HotaruAbility)ModelDb.Power<HotaruConvergingFragmentsPower>().ToMutable(),
                FingertipHabit => (HotaruAbility)ModelDb.Power<HotaruFingertipHabitPower>().ToMutable(),
                LuckyFavor => (HotaruAbility)ModelDb.Power<HotaruLuckyFavorPower>().ToMutable(),
                StillCovered => (HotaruAbility)ModelDb.Power<HotaruStillCoveredPower>().ToMutable(),
                ThreeBreaths => (HotaruAbility)ModelDb.Power<HotaruThreeBreathsPower>().ToMutable(),
                IncompleteChord => (HotaruAbility)ModelDb.Power<HotaruIncompleteChordPower>().ToMutable(),
                TripleSilence => (HotaruAbility)ModelDb.Power<HotaruTripleSilencePower>().ToMutable(),
                UnfadingScars => (HotaruAbility)ModelDb.Power<HotaruUnfadingScarsPower>().ToMutable(),
                BreathingShelter => (HotaruAbility)ModelDb.Power<HotaruBreathingShelterPower>().ToMutable(),
                SixSenseRemnants => (HotaruAbility)ModelDb.Power<HotaruSixSenseRemnantsPower>().ToMutable(),
                BreathAfterMiss => (HotaruAbility)ModelDb.Power<HotaruBreathAfterMissPower>().ToMutable(),
                InheritAnswer => (HotaruAbility)ModelDb.Power<HotaruInheritAnswerPower>().ToMutable(),
                FarewellInertia => (HotaruAbility)ModelDb.Power<HotaruFarewellInertiaPower>().ToMutable(),
                ThirdKnock => (HotaruAbility)ModelDb.Power<HotaruThirdKnockPower>().ToMutable(),
                _ => throw new InvalidOperationException(rule.Key)
            };
            power.Source = card;
            await PowerCmd.Apply(ctx,power,Self,1,Self,card);
            rhythm.Learn(id,card.IsUpgraded);
            return;
        }
        var target = play.Target;
        Gun? selected = target?.PetOwner == owner && target.Monster is HotaruPet pet && target == Pet(pet.Kind) ? pet.Kind : null;
        if (rule.Target is Aim.Cannon or Aim.Maximum && selected == null) return;
        if (rule.Target == Aim.Enemy && !(id == Salvo && card.IsUpgraded) && target?.IsEnemy != true) return;
        var gun = selected.GetValueOrDefault();
        bool previouslyTargeted = rhythm.Targeted;
        if (selected != null && manual) rhythm.Targeted = true;
        var foe = target!;
        bool broken = foe?.IsEnemy == true && board.Read(foe).BreakTurns > 0;
        int types = foe?.IsEnemy == true ? Debuffs(foe) : 0;
        bool fragile = foe?.IsEnemy == true && FragilePower.Count(foe) > 0;
        bool weak = foe?.IsEnemy == true && foe.HasPower<WeakPower>();
        int x = play.Resources.EnergyValue;
        int bonus = rhythm.Added(rule.Kind);
        int Value(string key) => card.DynamicVars[key].IntValue + bonus;
        int Count(string key) => roll.Bonus.AmplifyCount(Value(key));
        int Cards() => Count("Cards");
        int Charges() => Count("ChargePower");
        Task Guard() => Block(Value("Block") * roll.Bonus.DamageAndBlock, play);
        Task Vulnerability() => Apply<VulnerablePower>(ctx,target!,Count("VulnerablePower"),card);
        Task Fragility() => target!.IsAlive ? FragilePower.Apply(ctx,target,Count("FragilePower"),Self,card) : Task.CompletedTask;
        async Task HitCard(int extra = 0, int repeat = 1, string key = "Damage")
        {
            if (repeat > 0 && Fighting && target is { IsAlive:true, IsEnemy:true })
                repeat += GardenContent.AdditionalHits(play);
            for (int i = 0; i < repeat && Fighting && target is { IsAlive:true, IsEnemy:true }; i++)
                await Damage(ctx,target,Value(key) + extra,roll.Bonus.DamageAndBlock,card);
        }

        switch (id)
        {
            case Strike: await HitCard(); break;
            case Defend: await Guard(); break;
            case Stimulate:
                if (selected.HasValue) await Batch(ctx,[gun],Phase.Activate,card,extra:card.IsUpgraded ? 1 : 0);
                else if (target?.IsEnemy == true) await Batch(ctx,[Happiness],Phase.Fire,card,target,card.IsUpgraded ? 1 : 0);
                break;
            case Move.Charge: await Load(gun,Count("ExtraTriggers")); break;
            case Echo: echoes.Add(Count("BaseBlockBonus")); break;
            case Salvo: await Batch(ctx,Active,card.IsUpgraded ? Phase.Activate : Phase.Salvo,card,target); break;
            case UnendingContest:
                await (Run.Fate(Contest) switch
                {
                    Retirement.Sacrifice => Apply<HotaruContestSacrificePower>(ctx,target!,Count("Contest"),card),
                    Retirement.Redemption => Apply<HotaruContestRedemptionPower>(ctx,target!,Count("Contest"),card),
                    _ => Apply<HotaruContestPower>(ctx,target!,Count("Contest"),card)
                });
                break;
            case SeeYouAgain: await SeeAgain(ctx,card,Value("RecallLevel")); break;
            case Detonation: await Vulnerability(); await Fragility(); break;
            case RiftLight: await HitCard(); if (fragile) await Draw(ctx,Cards()); break;
            case Knock: await HitCard(broken ? Value("BreakDamage") : 0); break;
            case Rekindle: await HitCard(); if (roll.Best.Critical) await Energy(Count("Energy")); break;
            case ResonantFire:
            case CrossFracture:
                await HitCard();
                if (Fighting && (id == ResonantFire || broken) && await Choose(ctx) is { } fire)
                    await Batch(ctx,[fire],Phase.Activate,card);
                break;
            case Handoff: await HitCard(); if (previouslyTargeted) Gain(Charges()); break;
            case WarmPalms: await Guard(); Gain(Charges()); break;
            case Exhale:
                if ((await Hand(ctx,card,1)).Length > 0) Gain(Charges());
                break;
            case CoolingCycle: await Draw(ctx,Cards()); Gain(Charges()); break;
            case LeaningOn: await Guard(); await Load(gun,Count("ExtraTriggers")); break;
            case BurnWarmth:
                if (Charge > 0) { Gain(-1); await Load(gun,Count("ExtraTriggers")); }
                break;
            case WaitOpportunity: randomActivations += Count("ActivationCount"); if (card.IsUpgraded) await Guard(); break;
            case Buoy: await Missing(ctx,target!,Count("Times"),card); break;
            case EchoLocation: await Draw(ctx,Cards()); rhythm.Echo += Count("RollBonus"); break;
            case PocketSort: await Draw(ctx,Cards()); if (card.IsUpgraded) await Hand(ctx,card,1,true); break;
            case SideBySide: await Guard(); rhythm.DamageOnly += Count("DamagePercent"); break;
            case TripleScars: await HitCard(types * Value("DebuffDamage")); break;
            case DawnGap: await Vulnerability(); if (broken) await Fragility(); break;
            case CountScars:
                await HitCard();
                if (target!.IsAlive)
                    foreach (var group in target.Powers.Where(Basic).ToArray().GroupBy(p => p.GetType()))
                    {
                        foreach (var effect in group) await PowerCmd.Remove(effect);
                        if (!target.Powers.Any(p => p.GetType() == group.Key)) await Energy(Count("Energy"));
                    }
                break;
            case TrailingSilence: await HitCard(repeat:Value("Repeat")); rhythm.SkillReduction += Count("CostReduction"); break;
            case BreathingRhythm: rhythm.Breathe(Count("Attacks"),Count("Block")); break;
            case HeartWarmth: Gain(Charges()); await Guard(); break;
            case HesitationGap: await HitCard(); Gain(Charges() * (weak ? 2 : 1)); break;
            case LastBreath: Gain(Charges()); await Draw(ctx,Cards()); break;
            case LowEcho: await Guard(); if (roll.Best.Raw <= 30) rhythm.Lingering += Count("RollBonus"); break;
            case BeneathFracture: await HitCard(types > 0 ? Value("DebuffDamage") : 0); break;
            case LightPoints:
                await Batch(ctx,[gun],Phase.Activate,card);
                foreach (var enemy in Enemies) await Missing(ctx,enemy,Count("Times"),card);
                break;
            case AwaitReply:
                wing[gun].PendingReplyBlock += Count("Block");
                wing[gun].PendingReplyDraw += Cards();
                break;
            case WakingCommand: nextEnergy += Count("Energy"); wake.Enqueue(Count("Activations")); break;
            case AddLight: await Increase(ctx,gun,Count("BaseGain") + (roll.Best.Critical ? Count("CriticalGain") : 0)); break;
            case FirstBeats: rhythm.FirstBeatsGain += Count("BaseGain"); break;
            case TrustLight: wing[gun].PendingRollBonuses.Add(Count("RollBonus")); break;
            case BloodstainedScreen:
                if ((await Hand(ctx,card,1,true)).FirstOrDefault() is { } discarded)
                {
                    await Draw(ctx,Cards());
                    if (discarded.Type == CardType.Attack) await Guard();
                    if (discarded.Type == CardType.Skill) Gain(Charges());
                    if (discarded.Type == CardType.Power) await Energy(Count("Energy"));
                }
                break;
            case NextPage:
                await Draw(ctx,Cards());
                var eligible = await CardSelectCmd.FromHand(ctx, owner,
                    new CardSelectorPrefs(new LocString("cards", rule.Key+".selectionPrompt"),1),
                    c => c != card && !c.EnergyCost.CostsX && c.EnergyCost.GetWithModifiers(CostModifiers.None) >= 0, card);
                if (eligible.FirstOrDefault() is { } cheap)
                {
                    cheap.EnergyCost.AddThisTurn(-Count("CostReduction"));
                    cheap.InvokeEnergyCostChanged();
                }
                break;
            case EchoingWounds:
                if (weak) Gain(Charges());
                if (Vulnerable(target!)) await HitCard();
                if (fragile) await Guard();
                break;
            case ScarsPolyphony: await HitCard(repeat:Math.Min(Value("MaxHits"),types+1)); break;
            case ReplayPain:
                foreach (var unit in battle.Allies.Concat(battle.Enemies).ToArray())
                    foreach (var power in unit.Powers.Where(p => p.TypeForCurrentAmount == PowerType.Debuff).ToArray())
                        await PowerCmd.ModifyAmount(ctx,power,power.Amount,Self,card);
                break;
            case SilenceHere: await HitCard(types * Value("DebuffDamage")); if (broken) rhythm.ActivationPercent += Count("CannonBoost"); break;
            case TraceOldScar:
                CardKind[] kinds = [CardKind.Attack,CardKind.Skill,CardKind.Power];
                string[] titles = ["攻击","技能","能力"];
                var selections = titles.Select(title =>
                {
                    var desc = new LocString("cards",rule.Key+".choiceDescription");
                    desc.Add("CardType",title+"牌");
                    desc.Add("CostReduction",Count("CostReduction"));
                    return HotaruChoice.Token(owner,title+"牌",desc.GetFormattedText());
                }).ToArray();
                int picked = await HotaruChoice.Pick(ctx,owner,selections,false);
                if (picked >= 0) rhythm.Reductions[kinds[picked]] = rhythm.Reductions.GetValueOrDefault(kinds[picked]) + Count("CostReduction");
                break;
            case MissingOutline: await HitCard(types * Value("DebuffDamage")); await RandomShots(ctx,types); break;
            case OnlyThisBeat: Gain(Charges()); rhythm.RollPercent += Count("RollPercent"); break;
            case CertainVoice: await Draw(ctx,Cards()); rhythm.Certain++; break;
            case GiveYouChance: await Batch(ctx,[gun],Phase.Activate,card,chance:true); break;
            case GiveYouWarmth:
                if (Charge == 0) Gain(Count("Charge"));
                else { int give = Math.Min(Charge,Count("Charge")); Gain(-give); await Load(gun,give); }
                break;
            case FollowTrajectories: await HitCard(); await HitCard(repeat:acted.Count,key:"EchoDamage"); break;
            case OneVoiceEnough: await Batch(ctx,[gun],Phase.Activate,card,one:Count("BonusPercent")); break;
            case WarmEmptySeat:
                await Draw(ctx,Cards() + Run.Count);
                Gain(Charges() + Run.Count);
                if (card.IsUpgraded) await Hand(ctx,card,Value("ExhaustCards"));
                break;
            case EchoesUnfinished: await HitCard(repeat:x + Value("ExtraHits") + Run.Count); break;
            case ExtendedCoda: await Load(gun,x + Count("ExtraActions")); break;
            case BeatApart: await HitCard(repeat:Value("Repeat")); break;
            case HeldWarmth: await HitCard(); break;
            case MomentOfCalm: await Guard(); if (fragile) await Draw(ctx,Cards()); break;
            case VoiceFromLight: wing[gun].PendingLightVulnerable += Count("VulnerablePower"); wing[gun].PendingLightFragile += Count("FragilePower"); break;
            case StepUpward: await HitCard(ExtraActions * Value("ExtraActionDamage")); break;
            case UnconsciousAim:
                await HitCard();
                if (roll.Best.Score >= 75) await Draw(ctx,Cards());
                if (roll.Best.Score >= 91) await Guard();
                break;
            case UntilDawn: nextEnergy += Count("Energy"); break;
            case GentleTouch: await Missing(ctx,target!,3,card); await Draw(ctx,Cards()); break;
            case Sacrifice:
            case Redemption:
                if (Run.Retire(gun,id == Sacrifice ? Retirement.Sacrifice : Retirement.Redemption))
                {
                    owner.GetRelic<Millsage>()!.Changed();
                    await SyncPets();
                    UpdateCaps();
                    if (id == Sacrifice) await Energy(3);
                    var origin = card.DeckVersion ?? card;
                    if (origin.Pile?.Type == PileType.Deck) await CardPileCmd.RemoveFromDeck(origin,false);
                    foreach (var copy in owner.PlayerCombatState!.AllCards.Where(c => c == card || c.DeckVersion == origin).ToArray())
                        if (copy.Pile?.IsCombatPile == true) await CardPileCmd.RemoveFromCombat(copy);
                }
                break;
            default: throw new InvalidDataException("No Hotaru effect for " + rule.Key);
        }
    }

    private async Task<CardModel[]> Hand(Context ctx, HotaruCard source, int n, bool discard = false)
    {
        int available = owner.PlayerCombatState?.Hand.Cards.Count(c => c != source) ?? 0;
        if (available == 0 || n <= 0) return [];
        var prompt = discard ? CardSelectorPrefs.DiscardSelectionPrompt : CardSelectorPrefs.ExhaustSelectionPrompt;
        var prefs = new CardSelectorPrefs(prompt, Math.Min(available,n));
        var cards = discard
            ? await CardSelectCmd.FromHandForDiscard(ctx,owner,prefs,c => c != source,source)
            : await CardSelectCmd.FromHand(ctx,owner,prefs,c => c != source,source);
        var chosen = cards.Where(c => c != source && c.Pile?.Type == PileType.Hand).Distinct().Take(n).ToArray();
        foreach (var card in chosen)
            if (discard) await CardCmd.Discard(ctx,card);
            else await CardCmd.Exhaust(ctx,card);
        return chosen;
    }

    private async Task SeeAgain(Context ctx, HotaruCard card, int level)
    {
        switch (Run.Fate(Longing))
        {
            case Retirement.None: doubleLonging = true; break;
            case Retirement.Redemption:
                var retired = Battery.Originals.Where(g => Run.Lost(g) && !wing.Available(g,Run)).ToArray();
                if (retired.Length == 0) return;
                Gun chosen = retired[Next(retired.Length)];
                wing[chosen].RecalledUpgradeLevel = level;
                wing[chosen].RecalledSoulPercent = 50 + 10 * level;
                await SyncPets();
                break;
            case Retirement.Sacrifice:
                var pool = ModelDb.CardPool<HbrgoHotaruCardPool>().AllCards
                    .Where(c => c.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare).ToArray();
                var selection = await CardSelectCmd.FromSimpleGrid(ctx,pool,owner,
                    new CardSelectorPrefs(new LocString("cards","HOTARU_SEE_YOU_AGAIN.selectionScreenPrompt"),1));
                if (selection.FirstOrDefault() is not { } selected) return;
                var generated = battle.CreateCard(selected,owner);
                if (card.IsUpgraded) CardCmd.Upgrade(generated);
                await CardPileCmd.AddGeneratedCardToCombat(generated,PileType.Hand,owner);
                break;
        }
    }
}
