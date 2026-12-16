using System.Runtime.CompilerServices;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Chapter;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib;
using GameCards = MegaCrit.Sts2.Core.Models.Cards;

namespace HBRGOSakiMod.Runtime;

internal static partial class ChapterNarara
{
    private sealed record Entry(int Floor);
    private static readonly ConditionalWeakTable<IRunState,Entry> Entries = new();

    internal static void Register()
    {
        var registry = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        registry.RegisterPower<NararaSleepingPower>();
        registry.RegisterPower<NararaLayeredDpPower>();
        registry.RegisterPower<NararaLayeredHpPower>();
        registry.RegisterPower<NararaOverworkPower>();
        registry.RegisterPower<NararaGiveYouPower>();
        registry.RegisterPower<NararaPressurePower>();
        registry.RegisterPower<NararaNullificationPower>();
        registry.RegisterPower<TourGuidePower>();
    }

    internal static int Current => RunManager.Instance?.DebugOnlyGetState() is { } run &&
        Entries.TryGetValue(run, out var entry) ? entry.Floor : Narara.Floor(ChapterContent.NararaFloor);

    private static NararaShibaBossMonster? Boss(Creature target) =>
        target.IsEnemy && target.Monster is NararaShibaBossMonster monster ? monster : null;

    internal static int Penalty(Player player) =>
        player.Creature.CombatState?.HittableEnemies.Any(c => Boss(c)?.Office.Sleep > 0) == true ? 50 : 0;

    internal static HitResult Filter(Creature target, CardModel? card, HitResult result)
    {
        if (Boss(target) is not { } boss || WorldBattle.Enemies(target) is not { } board) return result;
        return boss.Office.Settle(board.Read(target), result, boss.Contest(card), board.Battle.CurrentSide == CombatSide.Player);
    }

    internal static Task After(PlayerChoiceContext choices, Creature target, CardModel? card, HitResult result) =>
        Boss(target) is { } boss && result.Settled > 0 && target.IsAlive
            ? boss.Landed(choices, card) : Task.CompletedTask;
}

public sealed partial class NararaShibaBoss
{
    private int floor;
    internal int Floor => floor > 0 ? floor : floor = ChapterNarara.Current;
    public override Dictionary<string,string> SaveCustomState() => new()
    {
        ["NararaInitialFloor"] = Floor.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };
    public override void LoadCustomState(Dictionary<string,string>? state)
    {
        if (int.TryParse(state?.GetValueOrDefault("NararaInitialFloor"), out int loaded) && loaded > 0) floor = loaded;
    }
    protected override IReadOnlyList<(MonsterModel,string?)> GenerateMonsters()
    {
        var group = base.GenerateMonsters();
        foreach (var (member, _) in group)
            if (member is NararaShibaBossMonster boss) boss.InitialFloor = Floor;
        return group;
    }
}

public sealed partial class NararaShibaBossMonster
{
    [SavedProperty] public int InitialFloor { get; internal set; }
    public override int MinInitialHp => InitialFloor > 0 ? InitialFloor : ChapterNarara.Current;
    public override int MaxInitialHp => MinInitialHp;
    internal Narara Office { get; private set; } = new();
    private Dictionary<Workday, MoveState> moves = [];
    private bool guided;
    private bool ending;
    private bool PlayerTurn => CombatState?.CurrentSide == CombatSide.Player;
    private int HitCount => Office.WorkHits(CombatState?.RunState.AscensionLevel ?? 0);

    public override async Task AfterAddedToRoom()
    {
        await base.AfterAddedToRoom();
        if (!Creature.IsEnemy) return;
        Office = new Narara();
        guided = CombatState!.Players.Any(WorldBattle.IsHero);
        if (guided)
        {
            var board = WorldBattle.For(CombatState);
            board.Prepare(Creature);
            var before = board.Read(Creature);
            decimal maximum = Math.Max(1, decimal.Floor(before.MaxDp * 100 / 30));
            var adjusted = before.ChangeMaxDp(maximum - before.MaxDp);
            board.Store(Creature, adjusted.WithResources(before.Hp, adjusted.MaxDp, before.Block));
        }
        else
        {
            int health = Math.Max(1, MinInitialHp / 10);
            await CreatureCmd.SetMaxAndCurrentHp(Creature, health);
            await PowerCmd.Apply<PlatingPower>(new ThrowingPlayerChoiceContext(), Creature, health, Creature, null);
        }
        Office.Initialize(Creature.MaxHp);
        await Sync(new ThrowingPlayerChoiceContext());
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var route = new ConditionalBranchState("NARARA_ROUTER");
        MoveState Build(Workday phase, string key, params AbstractIntent[] hints)
        {
            var move = new MoveState(key + "_MOVE", targets => Execute(phase, targets), hints) { FollowUpState = route };
            route.AddState(move, () => Office.Next == phase);
            return move;
        }
        moves = new()
        {
            [Workday.Sleep] = Build(Workday.Sleep,"GOOD_SLEEP", new SleepIntent(), new BuffIntent(), new HealIntent()),
            [Workday.Refusal] = Build(Workday.Refusal,"DO_NOT_WANT_TO_WORK", new DebuffIntent(true)),
            [Workday.Payday] = Build(Workday.Payday,"LOTS_OF_MONEY",new SingleAttackIntent(() => Payday())),
            [Workday.Work] = Build(Workday.Work,"WORK",new MultiAttackIntent(13, () => HitCount),new StatusIntent(18)),
            [Workday.Update] = Build(Workday.Update,"UPDATE",new BuffIntent()),
            [Workday.Rest] = Build(Workday.Rest,"OFF_WORK",new SleepIntent())
        };
        return new MonsterMoveStateMachine([route, ..moves.Values], moves[Workday.Sleep]);
    }

    private int Payday() => Narara.MoneyDamage(CombatState?.Players.Where(p => p.Creature.IsAlive)
        .Select(p => p.Gold).DefaultIfEmpty().Max() ?? 0);

    private async Task Execute(Workday phase, IReadOnlyList<Creature> targets)
    {
        if (CombatState == null || !Creature.IsAlive) return;
        var ctx = new ThrowingPlayerChoiceContext();
        int exhausted = 0;
        switch (phase)
        {
            case Workday.Sleep:
                await PowerCmd.Apply<StrengthPower>(ctx, Creature, 3, Creature, null);
                await Heal(.1m);
                break;
            case Workday.Refusal:
                foreach (var target in targets.Where(t => t.IsAlive))
                {
                    await PowerCmd.Apply<WeakPower>(ctx, target, 99, Creature, null);
                    await PowerCmd.Apply<FrailPower>(ctx, target, 99, Creature, null);
                    await PowerCmd.Apply<VulnerablePower>(ctx, target, 99, Creature, null);
                }
                break;
            case Workday.Payday:
                await DamageCmd.Attack(Payday()).FromMonster(this).Execute(ctx);
                break;
            case Workday.Work:
                await DamageCmd.Attack(13).FromMonster(this).WithHitCount(HitCount).Execute(ctx);
                if (Creature.IsEnemy && Creature.IsAlive) await Statuses();
                break;
            case Workday.Update:
                int n = CombatState.Players.Sum(p => p.PlayerCombatState?.Hand.Cards.Count(c => c.Type == CardType.Status) ?? 0);
                if (n == 0) break;
                decimal gained = guided ? decimal.Floor(Creature.MaxHp * .005m * n) : 100m * n;
                await CreatureCmd.SetMaxHp(Creature, Math.Min(int.MaxValue, Creature.MaxHp + gained));
                if (WorldBattle.Enemies(Creature) is { } board)
                    board.Store(Creature, board.Read(Creature).ChangeMaxHp(gained));
                await PowerCmd.Apply<StrengthPower>(ctx, Creature, n, Creature, null);
                await PowerCmd.Apply<PlatingPower>(ctx, Creature, 30 * n, Creature, null);
                break;
            case Workday.Rest:
                var statuses = CombatState.Players.SelectMany(p => p.PlayerCombatState!.AllCards)
                    .Where(c => c.Type == CardType.Status && c.Pile?.Type != PileType.Exhaust).ToArray();
                foreach (var card in statuses) await CardCmd.Exhaust(ctx, card);
                exhausted = statuses.Length;
                if (exhausted > 0 && WorldBattle.Enemies(Creature) is { } shields)
                {
                    var prior = shields.Read(Creature);
                    var shell = Combatant.Enemy(prior.MaxHp, prior.MaxDp, prior.Tier)
                        .ConfigureDestruction(shields.EquipmentCap);
                    shields.Store(Creature,shell.WithResources(prior.Hp, shell.MaxDp, prior.Block));
                }
                break;
        }
        Office.Advance(exhausted);
        if (Creature.IsEnemy) await Sync(ctx);
    }

    private Task Heal(decimal fraction)
    {
        decimal amount = Math.Min(decimal.Floor(Creature.MaxHp * fraction),
            Office.HealLimit(Creature.MaxHp) - Creature.CurrentHp);
        return amount > 0 ? CreatureCmd.Heal(Creature, amount) : Task.CompletedTask;
    }

    private async Task Statuses()
    {
        CardModel[] list = [ModelDb.Card<GameCards.Toxic>(),ModelDb.Card<GameCards.Infection>(),ModelDb.Card<GameCards.Wound>(),
            ModelDb.Card<GameCards.Void>(),ModelDb.Card<GameCards.Dazed>(),ModelDb.Card<GameCards.Wither>()];
        foreach (var player in CombatState!.Players.Where(p => p.Creature.IsAlive))
        foreach (var pile in new[] { PileType.Draw, PileType.Discard, PileType.Hand })
        foreach (var model in list)
            await CardPileCmd.AddGeneratedCardToCombat(CombatState.CreateCard(model,player),pile,null);
    }
}
