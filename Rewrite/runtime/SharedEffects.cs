using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.Shared.Technique;

namespace HBRGOSakiMod.Runtime;

public abstract partial class SharedCard
{
    public override CardMultiplayerConstraint MultiplayerConstraint => Move == Imitate
        ? CardMultiplayerConstraint.MultiplayerOnly : base.MultiplayerConstraint;

    protected override bool IsPlayable => Move switch
    {
        LastStand => IsMutable && Owner?.GetRelic<DeflectorProtection>()?.Dp == 0,
        Imitate => IsMutable && MayImitate(),
        RaptureScytheChoice or YingxiaFormationChoice => false,
        _ => true
    };

    public override async Task BeforeFlush(PlayerChoiceContext choices, Player player)
    {
        if (Move == LastStand && player == Owner && IsUpgraded && Pile?.Type is PileType.Draw or PileType.Discard &&
            Owner.GetRelic<DeflectorProtection>() is not { Dp: > 0 })
            await CardPileCmd.Add(this, PileType.Hand);
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choices, CardPlay play)
    {
        if (Move != Overwork || !play.IsFirstInSeries || !ReplayOrigin.Held(this, play.Card) ||
            play.Card.Owner != Owner || !Owner.Creature.IsAlive || Owner.PlayerCombatState == null) return;
        if (play.Card is GardenCard memory) GardenContent.Overwork(memory);
        else if (play.Card.IsUpgraded && play.Card.Pile?.Type != PileType.Deck) CardCmd.Downgrade(play.Card);
        if (Owner.Character is HbrgoSaki30A)
        {
            if (ThirtyABridge.Battle(Owner) is not { } live || !await live.ReduceShield(choices, 3))
                await HostCommands.LoseMaxHp(choices, Owner.Creature, 3, this);
        }
        else if (Owner.GetRelic<DeflectorProtection>() is { MaxDp: > 0 } shell) shell.ChangeMaximum(-1);
        else if (Owner.Creature.MaxHp > 1) await CreatureCmd.SetMaxHp(Owner.Creature, Owner.Creature.MaxHp - 1);
        if (EnergyCost.GetWithModifiers(CostModifiers.All) > 0)
        {
            EnergyCost.AddThisCombat(-1);
            InvokeEnergyCostChanged();
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext choices, CardPlay play)
    {
        Creature self = Owner.Creature;
        if (self.CombatState is not { } board || SharedPlay.For(Owner) is not { } state) return;
        await StarterHost.EnterShared(Owner, this, choices, state);
        if (!self.IsAlive || self.CombatState != board || CombatManager.Instance.IsOverOrEnding) return;
        var shield = Owner.GetRelic<DeflectorProtection>();
        var soul = Owner.GetRelic<RestorationMoment>();
        var anchor = Owner.GetRelic<SoulOfAnchor>();
        bool plus = IsUpgraded;
        var kind = Enum.TryParse<CardKind>(Spec.Kind, out var type) ? type : CardKind.Other;
        var target = play.Target;
        var result = state.FateDraw == 0 && kind != CardKind.Other && Move is not (Technique.Fate or Haste or RemoveDp)
            ? StarterHost.RollPool(play, state, new(kind) { Round = board.RoundNumber }) : null;
        if (result != null)
        {
            anchor?.Record(Spec.Key, result);
            await RewardCatalog.OnRoll(Owner, choices, result);
        }
        var context = new Context(soul?.Counter ?? 0, soul?.SpentThisCombat ?? 0, shield?.Dp ?? 0, self.Block,
            result?.Best.Score ?? 0, result?.Best.Critical == true, BowCards: Owner.Deck.Cards.OfType<SharedCard>()
                .Count(c => SharedRules.Mode(c.Move) == Requirement.Bow));
        int lost = SharedRules.PayDp(Move, plus, context.Dp);
        if (shield != null && lost > 0) shield.Store(shield.Resources.SpendDp(lost));
        if (Move == DestinedArrow)
        {
            await OfferArrows(choices, board);
            if (CombatManager.Instance.IsOverOrEnding || !self.IsAlive || self.CombatState != board) return;
        }
        Creature[] targets = TargetType == TargetType.AllEnemies ? board.HittableEnemies.ToArray()
            : target is { IsEnemy: true, IsAlive: true } ? [target] : [];
        decimal multiplier = result?.Bonus.DamageAndBlock ?? 1;
        int gauge = SharedRules.Counter(Move, plus, context);
        // Only real attack commands take extra hits. Hanging arrows arm a status
        // without attacking, and a single area attack shares its bonus across all foes.
        bool direct = targets.Length > 0 && SharedRules.DirectAttack(Move,
            Move == MimicFullBodyShot && WorldBattle.For(board).Read(targets[0]).BreakTurns > 0);
        int appended = direct ? GardenContent.AdditionalHits(play) : 0;
        int repeats = SharedRules.Hits(Move, appended, state.Combos > 0);
        bool hitLanded = false;
        var bow = StarterHost.BowPlan(Owner, TargetType == TargetType.AllEnemies, board.HittableEnemies.Count);
        foreach (var enemy in targets)
        {
            if (!enemy.IsAlive || !self.IsAlive) continue;
            var before = WorldBattle.For(board).Read(enemy);
            var current = context with { Fragile = HextechEffects.CountFragile(Owner, enemy), Broken = before.BreakTurns > 0,
                Destruction = (int)Math.Min(int.MaxValue, before.DestructionPercent) };
            if (Move == ArmorBreakSoulStrike) gauge = SharedRules.Counter(Move, plus, current);
            if (Move == MimicFullBodyShot)
            {
                await FragilePower.Apply(choices, enemy, SharedRules.Fragility(Move, plus, current), self, this);
                if (!current.Broken || !enemy.IsHittable) continue;
                var percent = FragilePower.ModifyHit(enemy, new Hit(0), true).DefenseDownPercent;
                current = current with { FragilePercent = percent };
                var enemies = WorldBattle.For(board);
                enemies.Store(enemy, enemies.Read(enemy).GainDestruction(SharedRules.FullBodyDestruction(percent, plus)));
            }
            decimal value = SharedRules.Damage(Move, plus, current);
            decimal total = 0;
            // Only the attack spreads. Card-specific debuffs still use the chosen target.
            Creature[] aimed = bow.Spread ? board.HittableEnemies.ToArray() : [enemy];
            for (int i = 0; value > 0 && i < repeats && self.IsAlive; i++)
            {
                var hit = new Hit(value)
                {
                    FormMultiplier = bow.Multiplier,
                    BreakPower = SharedRules.Mode(Move) == Requirement.Bow ? 2 : 1,
                    DestructionGainMultiplier = Move == MimicEvilEyeTidalSlash ? plus ? 2 : 1.5m : 1,
                    FinalMultiplier = multiplier * DriveHost.DamageFactor(Owner)
                };
                foreach (var foe in aimed)
                {
                    if (!self.IsAlive || !foe.IsHittable) continue;
                    var scaled = hit.WithNativeModifiers(self.GetPowerAmount<StrengthPower>(),
                        self.HasPower<WeakPower>() ? .75m : 1, foe.HasPower<VulnerablePower>() ? 1.5m : 1);
                    total += (await WorldBattle.Hit(choices, Owner, this, foe, scaled)).Settled;
                }
            }
            hitLanded |= total > 0;
            if (!enemy.IsAlive)
            {
                if (Move == Reap) gauge += plus ? 18 : 10;
                continue;
            }
            int fragile = SharedRules.Fragility(Move, plus, current);
            if (Move != MimicFullBodyShot && fragile > 0) await FragilePower.Apply(choices, enemy, fragile, self, this);
            async Task Apply<T>(int amount) where T : PowerModel =>
                await PowerCmd.Apply<T>(choices, enemy, amount, self, this);
            switch (Move)
            {
                case SoulIntimidation: await Apply<WeakPower>(2); break;
                case DoubleArmorBreak when current.Fragile > 0: await Apply<VulnerablePower>(plus ? 5 : 3); break;
                case MimicSaviorStrike when current.Score >= 75: await CreatureCmd.Stun(enemy); break;
                case MimicDivineCraft:
                    await Apply<WeakPower>(plus ? 3 : 2);
                    await Apply<VulnerablePower>(plus ? 3 : 2);
                    break;
                case MimicIceFlowerThousandArrows:
                    bool extra = context.BowCards >= (plus ? 3 : 5);
                    await Apply<VulnerablePower>((plus ? 5 : 3) + (extra ? plus ? 4 : 3 : 0));
                    if (extra && plus) await Apply<WeakPower>(2);
                    break;
                case RemoveDp:
                    await WorldBattle.Hit(choices, Owner, this, enemy, new Hit(before.Dp) { Route = HitRoute.DpOnly });
                    break;
                case MimicDreamBubble when total > 0 && enemy.IsHittable:
                    int echoes = 1 + GardenContent.AdditionalHits(play);
                    for (int i = 0; i < echoes && enemy.IsHittable && self.IsAlive; i++)
                        await WorldBattle.Hit(choices, Owner, this, enemy, new Hit(total) { Kind = HitKind.Fixed });
                    break;
                case FatePoints when current.Critical:
                    await Apply<VulnerablePower>(5);
                    await Apply<WeakPower>(5);
                    break;
                case ChargedShot or HangingShot: await Apply<HangingArrows>(SharedRules.Hanging(Move, plus)); break;
                case Yo: await Apply<MidSummerCurse>(1); break;
                case EhehePeroro: await Apply<IzumiAnger>(plus ? 2 : 3); break;
                case CoveringFire:
                    for (int i = 0; i < (plus ? 3 : 2) && enemy.IsAlive; i++)
                        await ThirtyABridge.Action(choices, Owner, enemy);
                    break;
            }
        }
        if (state.Combos > 0 && direct && hitLanded) state.Combos--;
        if (gauge != 0) soul?.Adjust(gauge);
        decimal block = SharedRules.Block(Move, plus, context);
        if (block > 0 && self.IsAlive) await CreatureCmd.GainBlock(self, block * multiplier, ValueProp.Move, play);
        int draw = SharedRules.Draw(Move, plus);
        if (draw > 0 && self.IsAlive) await CardPileCmd.Draw(choices, draw, Owner);
        int charge = SharedRules.Charge(Move, plus, context);
        if (charge > 0) state.Reserve.Change(result?.Bonus.AmplifyCount(charge) ?? charge);
        if (!self.IsAlive || self.CombatState != board) return;
        var allies = board.Players.Where(p => p.Creature.Side == self.Side && p.Creature.IsAlive).ToArray();
        async Task Buff<T>(int count) where T : PowerModel =>
            await PowerCmd.Apply<T>(choices, self, count, self, this);
        switch (Move)
        {
            case Strengthen:
                state.Rolls.AddPercent(plus ? 20 : 10, plus ? 4 : 3);
                state.Rolls.AddDice(1, plus ? 4 : 3);
                break;
            case ExtremeDodge: state.Rolls.AddPercent(-10, 2); break;
            case SoulBuffer: await Buff<BufferPower>(1); break;
            case OverdrawMovement: await PlayerCmd.GainEnergy(2, Owner); break;
            case ChargedShot or PallasCatDoll: await PlayerCmd.GainEnergy(1, Owner); break;
            case RedCrimsonExtraStrike:
                if (board.Allies.Any(a => a.PetOwner == Owner && a.IsAlive && a.Monster is RedCrimson))
                    state.CounterBonus += plus ? 3 : 2;
                break;
            case PowerRelease:
                state.Released = true;
                foreach (var unit in board.Allies.Where(a => a.PetOwner == Owner && a.IsAlive && a.Monster is RedCrimson))
                    ((RedCrimson)unit.Monster!).RaiseLevel();
                break;
            case ExtraGaugeStrike:
                if (board.Allies.FirstOrDefault(a => a.PetOwner == Owner && a.Monster is RedCrimson)?.Monster is RedCrimson red)
                    await red.Assist();
                break;
            case FocusedShot: state.Focus = true; break;
            case MimicMaidCultivation: state.Maids += 2; state.Rolls.AddPercent(20, 2); break;
            case MimicReminiscence:
                state.TemporaryStrength += plus ? 4 : 3; state.TemporaryDexterity += plus ? 2 : 1;
                await Buff<StrengthPower>(plus ? 4 : 3);
                await Buff<DexterityPower>(plus ? 2 : 1);
                break;
            case BeyondProtection when shield != null:
                state.Loan += lost;
                shield.returnedShield += lost;
                await shield.Borrow(lost);
                break;
            case Synergy: state.Synergy = true; break;
            case WithMe:
            {
                var rng = Owner.RunState.Rng.CombatCardGeneration;
                var gardenType = GardenContent.Types[rng.NextInt(GardenContent.Types.Count)];
                var memory = (GardenCard)board.CreateCard(ModelDb.GetById<CardModel>(ModelDb.GetId(gardenType)), Owner);
                try
                {
                    GardenContent.GrantRandomSkills(memory, CurrentUpgradeLevel, n => rng.NextInt(n));
                    await CardPileCmd.AddGeneratedCardToCombat(memory, PileType.Hand, Owner);
                }
                finally
                {
                    if (memory.Pile == null && !memory.HasBeenRemovedFromState) memory.RemoveFromState();
                }
                break;
            }
            case Live:
                await PlayerCmd.GainGold(plus ? 7 : 5, Owner);
                foreach (var ally in allies)
                    SharedPlay.For(ally)?.LiveConcert();
                break;
            case MimicShootingStarSong: GardenContent.SupportAttack(self, 35, plus ? 4 : 3); break;
            case MimicHeartFlutterSlide or KuraRiceBall:
            {
                int morale = Move == KuraRiceBall ? 1 : plus ? 3 : 2;
                foreach (var ally in board.Allies.Where(c => c.IsAlive))
                {
                    if (Move == KuraRiceBall && (ally.Player == null && !ally.HasPower<PhantomPower>() ||
                        TargetType != TargetType.AllAllies && ally != (target ?? self))) continue;
                    if (ally.Player is { } friend) GardenContent.Morale(friend, morale);
                    else
                    {
                        var aid = GardenContent.Aid(ally);
                        aid.Morale = Math.Min(10, aid.Morale + morale);
                    }
                }
                break;
            }
            case MimicWillActivation: state.Combos++; break;
            case Technique.Fate:
                state.FateDraw += plus ? 2 : 1;
                await Buff<StrengthPower>(3); await Buff<DexterityPower>(3);
                break;
            case NotAsItShouldBe:
                foreach (var card in Owner.PlayerCombatState!.DrawPile.Cards.Take(3).ToList()) await CardCmd.Exhaust(choices, card);
                state.Guaranteed = true;
                break;
            case NoSelfInDream:
                await HostCommands.LoseBlock(choices, self, context.Block);
                state.TemporaryStrength += context.Block / 3;
                if (context.Block >= 3) await Buff<StrengthPower>(context.Block / 3);
                break;
            case Acceleration: state.Acceleration += plus ? 25 : 20; break;
            case CommunicationMeeting:
                if (Owner.Relics.OfType<ElectronicSoldierManual31O>().FirstOrDefault() is { } m) m.Senses = m.Senses.Queue(0, 1);
                break;
            case CrimsonBladeFlow: state.GrantCrimson(plus ? 3 : 2); break;
            case IOnlyKnowWhatIKnow:
                await RecoverDiscards(choices);
                break;
            case Technique.AllRounder: state.SenseBoost = plus ? Senses.AllRounder.Enhanced : Senses.AllRounder.Basic; break;
            case LoliForm: state.Outgoing = plus ? .75m : .5m; break;
            case FatePoints when context.Critical:
                if (Owner.GetRelic<Overclock>() is { } bonusDrive) bonusDrive.Drive = bonusDrive.Drive.ChangeProgress(100);
                if (plus) await PlayerCmd.GainGold(77, Owner);
                break;
            case LastStand: state.LastStandDraw = 2; await Buff<VulnerablePower>(2); break;
            case MimicSpecialMeal:
                if (Owner.GetRelic<Overclock>() is { } od) od.Drive = od.Drive.ChangeProgress(100);
                break;
            case DamageTransfer: state.Transfer = true; break;
            case EnergyDrain: state.Draining = true; break;
            case ProtagonistPrivilege: state.Penalty += plus ? 7 : 10; break;
            case MimicMoonlight: state.Moonlight += 2; break;
            case Unfettered: state.Unfettered = true; break;
            case Imitate when target?.Player is { } ally && ally != Owner:
                await ImitateTurn(choices, board, ally);
                break;
            case HighSong:
                await ChooseSong(choices, board);
                break;
            case ShadowDanceSong or BlueSkySong or LostDaysSong:
                await PerformSong(choices, state, target, allies);
                break;
        }
        if (result != null) await StarterHost.SettlePool(choices, play, result);
    }
}
