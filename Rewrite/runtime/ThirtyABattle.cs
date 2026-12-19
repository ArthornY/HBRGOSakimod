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
    private readonly MomentOfReign book;
    private readonly Player owner;
    private Creature Self => owner.Creature;
    internal ICombatState Battle { get; }
    private Creature? pet;
    private PhantomEntry active = new(0, "");
    private PhantomEntry Effective => Power(NowIsTheTimeToReign) > 0 ? active.LevelBy(active.Level) : active;
    private int baseHp, dp, turnHits, actions, pendingBlock, nextCharge, nextStrength, nextDraw, nextEnergy;
    private bool broken, receivedShell, changedDp, firstBreak, consumed, entrust, onceAction, onceQuiet, shadow;
    private decimal bonusDamage, ownerDamage, inheritDamage, absorbDamage;
    private int strengthOnBreak, temporaryStrength;
    private readonly Dictionary<Song, int> powers = [];
    private readonly HashSet<Creature> marked = [];
    private readonly HashSet<Creature> processed = [];
    private readonly HashSet<Creature> servants = [];
    private Creature[] Minions => servants.Where(c => c.IsAlive && c.CombatState == Battle).ToArray();
    private PhantomEntry[] Materials => book.Entries.Where(e => e.Serial != active.Serial).ToArray();
    private int Turn => owner.PlayerCombatState?.TurnNumber ?? 0;

    internal PhantomBattle(MomentOfReign source)
    {
        book = source;
        owner = source.Owner;
        Battle = Self.CombatState!;
    }

    internal Creature? Main => pet is { IsAlive:true } && pet.CombatState == Battle ? pet : null;
    internal int Gene(string name, bool second = false) => (int)Math.Min(1_000_000, active.Bonus(name,second));
    internal int Power(Song id) => powers.GetValueOrDefault(id);
    internal int Gold => (int)Math.Min(int.MaxValue, active.Bonus("GoldHopper") + active.Bonus("GremlinMerc") +
        active.Bonus("FatGremlin"));
    internal decimal Reduction => Math.Min(50, Effective.Defense + (Turn % 2 == 0 ? active.Bonus("Rocket") : 0));
    internal decimal InheritedDefense => Main == null && Power(LetMeBearIt) > 0 ? absorbDamage : 0;
    private decimal Attack => Effective.Attack + bonusDamage + (Turn % 2 == 1 ? active.Bonus("Crusher") : 0);
    private int MaximumDp => (int)Math.Clamp(decimal.Floor((Main?.MaxHp ?? 0) * .2m) + active.BonusDp -
        book.PhantomLostMaxDp, 0, int.MaxValue);
    private int Rank => owner.RunState.CurrentRoom?.RoomType switch
    {
        RoomType.Boss => 4, RoomType.Elite => 2, _ => 1
    };
    internal SongState View => new(Main != null, book.PhantomReviveTurnNumber > 0, active.Serial > 0,
        Minions.Length, Materials.Length, Materials.Sum(e => e.Level), book.Entries.Length > 0,
        book.Known.Any(), actions, book.PhantomDamageTakenCount, Effective.Level,
        book.Entries.Select(e => e.Level).DefaultIfEmpty().Max());

    internal async Task Start(PlayerChoiceContext ctx)
    {
        Charge(EquipmentContent.Charge(owner));
        var options = book.Entries.Where(e => ThirtyABridge.Find(e.Monster) != null).ToArray();
        active = await Pick(ctx, options) ?? new PhantomEntry(0, ModelDb.Monster<SmallHopper>().Id.ToString())
            .LevelBy(book.InitialLevels);
        book.ActiveRosterEntryId = book.LastSummonedRosterEntryId = active.Serial;
        book.LastSummonedTemporaryData = active.Serial > 0 ? "" : active.Encode();
        var remaining = active.Serial > 0 ? book.Health(active.Serial) : null;
        if (remaining <= 0) Schedule();
        else await Summon(ctx, false, 1, remaining);
    }

    private async Task Summon(PlayerChoiceContext ctx, bool revive, decimal fraction, decimal? health = null)
    {
        if (Main != null || !Self.IsAlive || !Battle.HittableEnemies.Any()) return;
        var source = shadow ? ModelDb.Monster<RedCrimson>() : ThirtyABridge.Find(active.Monster);
        if (source == null) return;
        var model = source.ToMutable();
        if (model is RedCrimson red) red.Level = Effective.Level;
        var unit = Battle.CreateCreature(model, Self.Side, null);
        baseHp = unit.MaxHp;
        int maximum = Effective.Maximum(baseHp, book.PhantomMaxHpAdjustment);
        unit.SetMaxHpInternal(maximum);
        unit.SetCurrentHpInternal(Math.Clamp(health ?? decimal.Floor(maximum * fraction), 1, maximum));
        pet = unit;
        book.HasSummonedThisCombat = true;
        book.PhantomReviveTurnNumber = 0;
        book.PendingPhantomReviveMonsterId = "";
        await PlayerCmd.AddPet(unit, owner);
        await PowerCmd.Apply<PhantomPower>(ctx, unit, 1, Self, null);
        dp = MaximumDp;
        changedDp = true;
        broken = false;
        await SyncDp(ctx);
        if (revive)
        {
            if (Power(LetMeBearIt) > 0)
                await PowerCmd.Apply<StrengthPower>(ctx, Self, 4 * Power(LetMeBearIt), Self, null);
            if (owner.GetRelic<PhantomsOfBygoneDaysThirtyA>() is { } gift) await gift.Revive(ctx);
        }
        await SummonEffects(ctx, unit);
        unit.PrepareForNextTurn(Battle.HittableEnemies);
        Store();
    }

    private int Xp(int amount) => PhantomEntry.Reward(amount * (1L + Power(Familiarity)), book.Ticket);

    private void Update(PhantomEntry entry)
    {
        active = entry;
        if (entry.Serial > 0) book.Update(entry.Serial, _ => entry);
        else book.LastSummonedTemporaryData = entry.Encode();
        if (Main is { } unit) Resize(Effective.Maximum(baseHp, book.PhantomMaxHpAdjustment) - unit.MaxHp);
    }

    internal void Resize(int change)
    {
        if (change == 0 || Main is not { } unit) return;
        int hp = unit.CurrentHp;
        unit.SetMaxHpInternal(Math.Clamp(unit.MaxHp + (long)change, 1, int.MaxValue));
        unit.SetCurrentHpInternal(Math.Clamp(hp + (long)Math.Max(0, change), 1, unit.MaxHp));
        dp = Math.Min(dp, MaximumDp);
        changedDp = true;
        Store();
    }

    private void Store()
    {
        if (active.Serial > 0 && pet != null)
        {
            int permanent = active.Maximum(baseHp, book.PhantomMaxHpAdjustment);
            book.Store(active.Serial, Math.Min(permanent, pet.CurrentHp));
        }
    }

    internal void Commit()
    {
        Store();
        if (book.PendingCombatExperience > 0) Update(active.Gain(book.PendingCombatExperience));
    }

    private void Schedule()
    {
        book.PhantomReviveTurnNumber = Math.Max(1, Turn + 4 - Power(EcstaticCorridor));
        book.PendingPhantomReviveMonsterId = active.Monster;
    }

    private async Task Accelerate(PlayerChoiceContext ctx, int amount, decimal fraction = 1)
    {
        if (Main != null || book.PhantomReviveTurnNumber == 0) return;
        book.PhantomReviveTurnNumber -= amount;
        if (book.PhantomReviveTurnNumber <= Turn) await Summon(ctx, true, fraction);
    }

    private void Charge(int amount)
    {
        if (amount <= 0 || SharedPlay.For(owner) is not { } shared) return;
        shared.Reserve.Change(amount);
    }

    internal async Task BeginTurn(PlayerChoiceContext ctx)
    {
        turnActions = turnHits = 0;
        onceAction = onceQuiet = consumed = entrust = false;
        marked.Clear();
        await Accelerate(ctx, 0);
        if (Main == null) Charge(Power(AwaitingReturn));
        else await TurnEffects(ctx, Main);
    }

    internal async Task TurnReady(PlayerChoiceContext ctx)
    {
        if (owner.GetRelic<PhantomsOfBygoneDaysThirtyA>() is { } gift) await gift.Grant(ctx);
        if (nextEnergy > 0) await PlayerCmd.GainEnergy(nextEnergy, owner);
        if (nextDraw > 0) await CardPileCmd.Draw(ctx, nextDraw, owner);
        if (pendingBlock > 0) await CreatureCmd.GainBlock(Self, pendingBlock, ValueProp.Unpowered, null);
        if (nextStrength > 0)
        {
            await PowerCmd.Apply<StrengthPower>(ctx, Self, nextStrength, Self, null);
            temporaryStrength += nextStrength;
        }
        Charge(nextCharge);
        nextStrength = nextDraw = nextEnergy = pendingBlock = nextCharge = 0;
    }

    internal async Task Entry(PlayerChoiceContext ctx)
    {
        await Act(ctx);
        await OrderMinions(ctx);
    }

    internal async Task EndTurn(PlayerChoiceContext ctx)
    {
        if (Quiet) copies += Power(EnduringAfterimage);
        await Entry(ctx);
        if (Turn == 1 && Main != null) await Child(ctx, "TwoTailedRat", active.Bonus("TwoTailedRat"));
        if (temporaryStrength > 0)
        {
            await PowerCmd.Apply<StrengthPower>(ctx, Self, -temporaryStrength, Self, null);
            temporaryStrength = 0;
        }
        shieldInstead = 0;
    }

    internal async Task Death(PlayerChoiceContext ctx, Creature creature)
    {
        if (!processed.Add(creature)) return;
        bool minion = servants.Remove(creature);
        if (Main is { } unit && unit != creature)
        {
            if (minion) bonusDamage += active.Bonus("CorpseSlug", true);
            await Buff(ctx, unit, "Strength", active.Bonus("TestSubject") + (minion ? active.Bonus("CorpseSlug") : 0));
        }
        if (creature != pet)
        {
            if (!creature.IsEnemy || creature.Monster is not { ShouldShowInCompendium:true } kind) return;
            book.PendingCombatExperience += Xp(Rank);
            if (!creature.HasPower<MinionPower>()) book.Add(kind, 1, Rank);
            return;
        }

        inheritDamage = Attack;
        absorbDamage = Reduction;
        if (active.Serial > 0) book.Store(active.Serial, 0);
        pet = null;
        Update(active.LevelBy(-1));
        Schedule();
        if (Power(RefuseToLeave) > 0)
        {
            await CreatureCmd.GainBlock(Self, Power(RefuseToLeave), ValueProp.Unpowered, null);
            Charge(2);
        }
        if (owner.PlayerCombatState is { } state)
            foreach (var card in state.DrawPile.Cards.OfType<DistantPrayerHbrgoSaki>().ToArray())
                await CardPileCmd.Add(card, PileType.Hand);
        if (Power(LingeringOn) > 0)
        {
            await CardPileCmd.Draw(ctx, Power(LingeringOn), owner);
            decimal gain = inheritDamage * Power(LingeringOn) / 2;
            InheritedBonus += gain;
            ownerDamage += gain;
            if (!book.HasUsedLingeringReviveThisCombat)
            {
                book.HasUsedLingeringReviveThisCombat = true;
                await Summon(ctx, true, .25m);
            }
        }
        if (book.PhantomReviveTurnNumber <= Turn) await Accelerate(ctx, 0);
    }

    internal bool Absorb(decimal amount, bool dryRun)
    {
        if (dp <= 0 || amount <= 0) return false;
        if (dryRun) return true;
        dp = Math.Max(0, dp - (int)Math.Min(int.MaxValue, decimal.Ceiling(amount)));
        broken |= dp == 0;
        receivedShell = true;
        changedDp = true;
        return true;
    }

    internal async Task SupportDp(PlayerChoiceContext ctx, int percent, int cap = 100)
    {
        if (Main == null) return;
        int maximum = MaximumDp;
        int delta = (int)(maximum * (long)percent / 100);
        if (delta < 0) { await ShiftDp(ctx, delta); return; }
        int next = (int)Math.Min(int.MaxValue, Math.Min((long)maximum * cap / 100, dp + (long)delta));
        if (next <= dp) return;
        dp = next;
        changedDp = true;
        await SyncDp(ctx);
    }

    private async Task ShiftDp(PlayerChoiceContext ctx, int amount)
    {
        if (Main == null) return;
        int before = dp;
        dp = Math.Clamp(dp + amount, 0, MaximumDp);
        broken |= before > 0 && dp == 0;
        changedDp = true;
        await SyncDp(ctx);
    }

    private async Task SyncDp(PlayerChoiceContext ctx)
    {
        if (!changedDp || Main is not { } unit) return;
        changedDp = false;
        if (broken)
        {
            broken = false;
            await PowerCmd.Apply<WeakPower>(ctx, unit, 1, Self, null);
            if (!firstBreak && Power(UnbrokenRemnant) > 0)
            {
                dp = Math.Min(MaximumDp, dp + Power(UnbrokenRemnant));
                await PowerCmd.Apply<StrengthPower>(ctx, unit, strengthOnBreak, Self, null);
            }
            await Buff(ctx, unit, "Intangible", active.Bonus("SoulFysh"));
            firstBreak = true;
        }
        if (unit.GetPower<PhantomHighDimensionalShellPower>() is { } power)
        {
            if (power.Amount != dp) await PowerCmd.ModifyAmount(ctx, power, dp - power.Amount, Self, null);
        }
        else if (dp > 0) await PowerCmd.Apply<PhantomHighDimensionalShellPower>(ctx, unit, dp, Self, null);
    }

    internal async Task Injury(PlayerChoiceContext ctx, Creature target, DamageResult result, ValueProp props, Creature? dealer)
    {
        if (target != pet) return;
        bool hitShield = receivedShell;
        receivedShell = false;
        await SyncDp(ctx);
        if (result.UnblockedDamage <= 0 && !hitShield) return;
        Store();
        if (dealer is { IsEnemy:true, IsAlive:true } && props.IsPoweredAttack())
        {
            if (Gene("InfestedPrism") > 0)
                await PowerCmd.Apply<PhantomPollutionPower>(ctx,dealer,Gene("InfestedPrism"),target,null);
            if (Gene("Entomancer") > 0)
                await PowerCmd.Apply<PhantomNextTurnStrengthLossPower>(ctx,dealer,Gene("Entomancer"),target,null);
        }
        await HalfLife(ctx, target);
        if (entrust && props.IsPoweredAttack()) pendingBlock += result.TotalDamage;
        book.PhantomDamageTakenCount++;
        if (++turnHits <= Power(ProofThroughPain))
        {
            Charge(2);
            await CardPileCmd.Draw(ctx, owner);
        }
        if (Power(PainResonance) > 0 && Enemy() is { } enemy)
            await WorldBattle.Hit(ctx, owner, null, enemy, new Hit(Power(PainResonance)) { Kind = HitKind.Fixed });
    }

    internal Task Exhausted(PlayerChoiceContext ctx) =>
        Main is { } unit && Power(PainOfHellfire) > 0 ?
            PowerCmd.Apply<VigorPower>(ctx, unit, Power(PainOfHellfire), Self, null) : Task.CompletedTask;
}
