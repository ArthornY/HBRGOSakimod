using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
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
    private readonly Player owner;
    private readonly ICombatState battle;
    private readonly Wing wing;
    private readonly SoulDice dice;
    private readonly Rhythm rhythm = new();
    private readonly HashSet<Gun> acted = [];
    private readonly List<int> echoes = [];
    private readonly Queue<int> wake = [];

    private int randomActivations, nextEnergy, turns;
    private bool lucky, pan, shelter, inheritedThisTurn;
    private decimal beforeDp, damageBuff, turnBuff;
    private Gun? piano;
    private Die? inherited;
    private bool resolvingCritical;
    private int queuedCritical;
    private readonly EnemyBoard board;
    internal Battery Run { get; }
    internal int ExtraActions { get; private set; }
    private readonly HBRGOSakiMod.Senses.ChargeReserve pool;
    internal int Charge { get => pool.Amount; private set => pool.Set(value); }
    internal HotaruCombat(Player player, Battery run, Wing state)
    {
        owner = player;
        pool = SharedPlay.For(owner)!.Reserve;
        Run = run;
        wing = state;
        firing = new Firing(run,wing,rhythm);
        battle = player.Creature.CombatState!;
        board = WorldBattle.For(battle);
        dice = RollControl.Create(owner,
            Manual == null ? null : new FateCombat(Manual.Fate));
    }

    private Creature Self => owner.Creature;
    private HotaruElectronicSoldierManual? Manual => owner.GetRelic<HotaruElectronicSoldierManual>();
    private DeflectorProtection? Dp => owner.GetRelic<DeflectorProtection>();
    private bool Alive => Self.CombatState == battle && Self.IsAlive;
    private bool Fighting => Alive && battle.HittableEnemies.Count != 0;
    private Creature[] Enemies => [.. battle.HittableEnemies];
    private int Level(Gun g) => wing.Level(g,Run);
    internal (int Now,int Max,int Level) Soul(Gun gun) =>
        (wing.Soul(gun,Run),wing[gun].RecalledUpgradeLevel > 0
            ? 50 + 10 * Level(gun) + wing[gun].RecalledSoulMaximumBonus : Run.Max(gun),Level(gun));
    private int Next(int count) => owner.RunState.Rng.Niche.NextInt(count);
    private static CardKind Kind(CardType type) => type switch
    {
        CardType.Skill => CardKind.Skill, CardType.Power => CardKind.Power,
        CardType.Attack => CardKind.Attack, _ => CardKind.Other
    };
    private bool Pulse<T>() where T : HotaruReward
    {
        if (owner.GetRelic<T>() is not { Available:true } relic) return false;
        relic.Pulse();
        return true;
    }

    internal Creature? Pet(Gun kind) => owner.PlayerCombatState?.Pets.FirstOrDefault(c =>
        c.IsAlive && c.CombatState == battle && c.Monster is HotaruPet pet && pet.Kind == kind);
    internal Gun[] Active => Enum.GetValues<Gun>().Where(g => wing.Available(g,Run) && Pet(g) != null).ToArray();

    private async Task SyncPets()
    {
        foreach (var g in Enum.GetValues<Gun>())
        {
            var current = Pet(g);
            if (!wing.Available(g,Run))
            {
                if (current == null) continue;
                if (owner.PlayerCombatState?.Pets is IList<Creature> pets && !pets.IsReadOnly) pets.Remove(current);
                await CreatureCmd.Escape(current);
                continue;
            }
            if (current != null) continue;
            var model = ModelDb.GetById<MonsterModel>(ModelDb.GetId(HotaruPet.Models[(int)g]));
            var pet = battle.CreateCreature(model.ToMutable(), Self.Side, null);
            await PlayerCmd.AddPet(pet, owner);
            var ctx = new BlockingPlayerChoiceContext();
            if (g == Endgame) await Apply<HotaruFinalSoul>(ctx,pet,1);
            else await Apply<HotaruSoul>(ctx,pet,1);
            pet.PrepareForNextTurn(battle.Enemies);
        }
    }

    internal async Task Begin()
    {
        var ctx = new BlockingPlayerChoiceContext();
        if (Level(Happiness) >= 1) wing[Happiness].NextHappinessIncrease = 3;
        Gain(EquipmentContent.Charge(owner));
        await SyncPets();
        int stats = Run.Rainbow >= 5 ? Run.Rainbow * Run.Rainbow : 0;
        await Apply<StrengthPower>(ctx,Self,stats + (Level(Contest) >= 3 ? 2 : 0));
        await Apply<DexterityPower>(ctx,Self,stats + (Level(Longing) >= 2 ? 2 : 0));
        if (Level(Coffin) >= 3)
        {
            int missing = Self.MaxHp - Self.CurrentHp;
            await CreatureCmd.Heal(Self,6);
            if (missing < 6 && Dp is { } dp)
            {
                var receipt = dp.Recover(6 - missing);
                if (Level(Longing) >= 4) dp.ChangeMaximum(decimal.Floor(receipt.Overflow * .2m));
            }
        }
        if (Level(Coffin) >= 5) damageBuff += (Dp?.MaxDp ?? 0) / 100m;
        if (Level(Coffin) == 7) await Apply<BarricadePower>(ctx,Self,1);
        UpdateCaps();
        await SyncCharge(ctx);
        if (Pulse<TheLastStage>()) await Batch(ctx,Active,Phase.Activate);
        if (Pulse<StreetPiano>() && await Choose(ctx) is { } selected)
        {
            piano = selected;
            await Batch(ctx,[selected],Phase.Activate);
        }
    }

    private void UpdateCaps()
    {
        if (Level(Happiness) < 5 && Level(Coffin) < 6) return;
        foreach (var target in Enemies)
        {
            int amount = (Level(Happiness) >= 5 ? 200 : 0) + (Level(Coffin) >= 6 ? target.GetPowerAmount<DoomPower>() : 0);
            board.Store(target, board.Read(target).ConfigureDestruction(amount + board.EquipmentCap, Level(Happiness) >= 6));
        }
    }

    internal async Task Start(Context ctx)
    {
        board.TickRound();
        rhythm.Reset();
        ExtraActions = 0;
        acted.Clear();
        inheritedThisTurn = pan = shelter = false;
        turns++;
        turnBuff = 0;
        doubleLonging = false;
        if (turns == 2 && piano is { } key && Pet(key) != null && Pulse<StreetPiano>())
            await Batch(ctx,[key],Phase.Activate);
        if (Run.Sign > 0 && Run.Lost(Happiness)) damageBuff += turns * 20;
        if (rhythm[FarewellInertia] != 0) Gain(rhythm[FarewellInertia,"BaseCharge"] + Run.Count);
        int energy = nextEnergy + (Level(Absolution) >= 4 ? 1 : 0) + (Run.Rainbow >= 4 ? Run.Rainbow-2 : 0);
        nextEnergy = 0;
        await Energy(energy);
        if (Run.Rainbow >= 2) await Draw(ctx,2);
        if (rhythm[BreathingShelter] > 0 && Enemies.Any(e => e.HasPower<WeakPower>()) && RandomGun() is { } safe)
            wing[safe].Charge(rhythm[BreathingShelter,"ExtraActions"]);
        while (wake.TryDequeue(out int times))
            if (await Choose(ctx) is { } g)
                for (int j = 0; j < times && Fighting; j++) await Batch(ctx,[g],Phase.Activate);
        int scheduled = randomActivations;
        randomActivations = 0;
        await RandomShots(ctx,scheduled);
        await Batch(ctx,Active,Phase.Start);
        await SyncCharge(ctx);
    }

    internal async Task Finish(Context ctx)
    {
        await Batch(ctx,Active,Phase.End);
        foreach (int extra in echoes) await Batch(ctx,[Coffin, Longing],Phase.Start,extra:extra);
        echoes.Clear();
        await SyncCharge(ctx);
    }

    private Gun? RandomGun()
    {
        var active = Active;
        return active.Length == 0 ? null : active[Next(active.Length)];
    }

    private async Task RandomShots(Context ctx, int times)
    {
        for (int i = 0; i < times && Fighting && RandomGun() is { } g; i++) await Batch(ctx,[g], Phase.Activate);
    }

    private async Task<Gun?> Choose(Context ctx)
    {
        var options = Active;
        if (options.Length == 0) return null;
        if (options.Length == 1) return options[0];
        var choices = options.Select(g => HotaruChoice.Token(owner, g, Run, false)).ToArray();
        int index = await HotaruChoice.Pick(ctx,owner,choices,false);
        return index < 0 || Pet(options[index]) == null ? null : options[index];
    }

    private Task Apply<T>(Context ctx, Creature target, decimal n, CardModel? source = null) where T : PowerModel =>
        n > 0 && target.IsAlive ? PowerCmd.Apply<T>(ctx,target,n,Self,source) : Task.CompletedTask;
    private Task Draw(Context ctx, int n) => n > 0 && Alive ? CardPileCmd.Draw(ctx,n,owner) : Task.CompletedTask;
    private Task Energy(int n) => n > 0 && Alive ? PlayerCmd.GainEnergy(n,owner) : Task.CompletedTask;
    private Task Block(decimal n, CardPlay? play = null) => n > 0 && Alive
        ? CreatureCmd.GainBlock(Self,n,play == null ? ValueProp.Unpowered : ValueProp.Move,play)
        : Task.CompletedTask;
    private void Gain(int n) => Charge = (int)Math.Clamp((long)Charge + n, 0, int.MaxValue);

    private async Task SyncCharge(Context ctx)
    {
        if (!Alive) return;
        var status = Self.GetPower<HotaruChargeDisplay>();
        if (status == null) await Apply<HotaruChargeDisplay>(ctx,Self,Charge);
        else if (Charge == 0) await PowerCmd.Remove(status);
        else if (Charge != status.Amount) status.SetAmount(Charge);
    }

    private async Task Load(Gun g, int count)
    {
        if (count <= 0 || Pet(g) == null) return;
        wing[g].Charge(count);
        await Block(rhythm.Cover());
    }

    internal bool Replay(CardModel card) => card.Owner == owner && rhythm.ManualPlays == 0 &&
        Run.Fate(Absolution) == Retirement.Sacrifice && rhythm[MyIndulgence] > 0;

    internal decimal Cost(CardModel card, decimal price) => Replay(card) && rhythm[MyIndulgence,"+"] > 0 ? 0 :
        Math.Max(0, price - rhythm.Reduction(Kind(card.Type),card is HotaruHeldWarmth, Charge));

    private static bool Basic(PowerModel power) => power is VulnerablePower or WeakPower or FragilePower;
    private bool Vulnerable(Creature c) => c.HasPower<VulnerablePower>() || Level(Contest) >= 6 && FragilePower.Count(c) > 0;
    private bool Trio(Creature c) => Vulnerable(c) && c.HasPower<WeakPower>() && FragilePower.Count(c) > 0;
    private static int Debuffs(Creature c) => c.Powers.Where(p => p.TypeForCurrentAmount == PowerType.Debuff)
        .Select(p => p.Id).Distinct().Count();

    internal async Task Changed(Context ctx, PowerModel power, decimal delta)
    {
        if (!Alive || power.Owner is not { IsEnemy:true } enemy) return;
        if (power is DoomPower) UpdateCaps();
        if (delta <= 0 || power.TypeForCurrentAmount != PowerType.Debuff) return;
        var extra = rhythm.Debuff(enemy.CombatId ?? 0, power.Id.Entry, Basic(power));
        await Energy(extra.Energy);
        Gain(extra.Charge);
        if (extra.Charge > 0) await SyncCharge(ctx);
        if (extra.Growth > 0) foreach (var g in Active) await Increase(ctx,g,extra.Growth);
    }

    internal async Task BeforeHit(Context ctx, Creature? dealer)
    {
        beforeDp = Dp?.Dp ?? 0;
        if (!shelter && rhythm[BreathingShelter] > 0 && dealer?.HasPower<WeakPower>() == true)
        {
            shelter = true;
            await Block(rhythm[BreathingShelter,"BlockReward"]);
        }
    }

    internal async Task AfterHit(Context ctx, Creature? dealer, DamageResult result)
    {
        decimal loss = beforeDp - (Dp?.Dp ?? 0);
        if (Level(Coffin) >= 2 && dealer is { IsAlive:true, IsEnemy:true })
            await Apply<DoomPower>(ctx,dealer,Math.Max(0,loss) + result.UnblockedDamage);
        if (loss <= 0 || Dp?.Dp != 0) return;
        Charge = 0;
        await SyncCharge(ctx);
        if (!pan && Pulse<SmilingPanKeychain>())
        {
            pan = true;
            await Batch(ctx, Active, Phase.Activate);
        }
    }

    internal async Task Blocked(decimal amount, CardModel? source)
    {
        if (Run.Fate(Coffin) != Retirement.Sacrifice || rhythm[MyCoffin] == 0 || !Fighting) return;
        await ShieldCrash(new BlockingPlayerChoiceContext(), amount * rhythm[MyCoffin,"SacrificePercent"] / 100, true, source);
    }

    private async Task ShieldCrash(Context ctx, decimal amount, bool doom, CardModel? source)
    {
        if (amount < 1 || Enemies.MaxBy(c => c.CurrentHp) is not { } foe) return;
        await WorldBattle.Hit(ctx, owner, source, foe, new Hit(amount) { Route = HitRoute.DpOnly, Kind = HitKind.Fixed });
        if (doom) await Apply<DoomPower>(ctx, foe, amount, source);
    }

    private async Task Missing(Context ctx, Creature target, int count, CardModel? card)
    {
        var names = new List<int>();
        if (!target.HasPower<WeakPower>()) names.Add(0);
        if (!Vulnerable(target)) names.Add(1);
        if (FragilePower.Count(target) == 0) names.Add(2);
        while (count-- > 0 && names.Count > 0 && target.IsAlive)
        {
            int index = Next(names.Count);
            int type = names[index];
            names.RemoveAt(index);
            if (type == 0) await Apply<WeakPower>(ctx,target,1,card);
            if (type == 1) await Apply<VulnerablePower>(ctx,target,1,card);
            if (type == 2) await FragilePower.Apply(ctx,target,1,Self,card);
        }
    }
}
