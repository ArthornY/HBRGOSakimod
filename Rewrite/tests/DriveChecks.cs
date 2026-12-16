using System.Reflection;
using HBRGOSakiMod.Overdrive;

namespace HBRGOSakiMod.Tests;

internal static class DriveChecks
{
    public static void Run()
    {
        static void Check(bool ok) { if (!ok) throw new InvalidOperationException("Overdrive regression"); }
        GateInterleavings();
        var song = TurnBonus.ShadowDance;
        Check(song.Draw == 3 && song.DamageFactor == 1);
        Check(song.EnergyFor(0) == 2 && song.EnergyFor(1) == 3);
        var budget = new PartyBudget().EnterAct(1);
        Check(budget.Remaining == 3 && budget.EnterAct(1) == budget);
        Check(budget.EnterAct(3).Win(Victory.Elite).Remaining == 8);
        Check(budget.EnterAct(3).Win(Victory.Boss).Remaining == 9);
        Check(budget.EnterAct(2).Win(Victory.Normal).Remaining == 5);
        Check(new Meter(2).Credit(199.995m).Level == 1);
        Check(new Meter(2).Credit(199.994m).Level == 0);
        var ledger = new ChargeLedger();
        ledger.StartCard(3, CardKind.Power, 2);
        ledger.StartCard(4, CardKind.Skill);
        Check(ledger.EndCard(4, false) == 0 && ledger.EndCard(3) == 20 && ledger.EndCard(3) == 0);
        Check(ledger.Hit(42, 4, 2, 1.25m) == 10 && ledger.Hit(42, 4) == 0);
        for (int players = 1; players <= 4; players++)
        for (int level = 1; level <= 3; level++)
        {
            var baseMeter = new Meter(players);
            Check(baseMeter.Begin(budget, level) == null);
            var full = baseMeter.ChangeProgress(500);
            Check(full.Level == 3 && full.Begin(default, level) == null);
            var (active, left) = full.Begin(budget, level)!.Value;
            Check(left.Remaining == 3 - level && active.Begin(budget, 1) == null);
            Check(active.Bonus.Energy == new[] { 0, 2, 2, 3 }[level]);
            Check(active.Bonus.Draw == new[] { 0, 3, 5, 8 }[level]);
            Check(active.Bonus.DamageFactor == new[] { 1m, 1.1m, 1.2m, 1.5m }[level]);
            Check(active.Credit(25).Promote(3).Finish().Charge == 25 + players * (3 - level) * 100);
            Check(active.Credit(9999).Finish().Charge == full.Charge);
            var reward = baseMeter.Begin(default, level, reward: true)!.Value;
            Check(reward.Meter.Credit(4).Finish().Charge == 4 && reward.Budget == default);
        }
    }

    private static void GateInterleavings()
    {
        // Exercise all seven-callback histories of draw completion, native ready
        // quorum and combat teardown. Late callbacks must never trigger a second
        // restoration or revive an aborted battle.
        for (int history = 0; history < 2187; history++)
        {
            var gate = new Transition();
            bool drew = false, voted = false, stopped = false;
            int closes = 0, releases = 0;
            int encoded = history;
            for (int step = 0; step < 7; step++, encoded /= 3)
            {
                switch (encoded % 3)
                {
                    case 0:
                        if (!stopped) drew = true;
                        if (gate.DrawComplete()) closes++;
                        break;
                    case 1:
                        if (!stopped) voted = true;
                        if (gate.AllReady()) closes++;
                        break;
                    default:
                        stopped = true;
                        if (gate.Release()) releases++;
                        break;
                }
                if (closes != (drew && voted ? 1 : 0) || releases != (stopped ? 1 : 0)
                    || gate.Released != stopped || gate.Playing != (drew && !voted && !stopped))
                    throw new InvalidOperationException($"OD transition mismatch ({history}, step {step})");
            }
        }
    }

    // All calls below read metadata only. Do not construct CombatManager or
    // install Harmony patches in the test runner.
    internal static void ValidateHost(Assembly runtime)
    {
        var api = runtime.GetType("HBRGOSakiMod.Runtime.DriveHost", true)!;
        var player = api.GetMethod("CurrentToken")!.GetParameters()[0].ParameterType;
        var game = player.Assembly;
        var manager = game.GetType("MegaCrit.Sts2.Core.Combat.CombatManager", true)!;
        var queues = game.GetType("MegaCrit.Sts2.Core.GameActions.Multiplayer.ActionQueueSet", true)!;
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var list = queues.GetField("_actionQueues", instance)?.FieldType.GenericTypeArguments.SingleOrDefault();
        if (list?.GetField("actions", instance) == null ||
            list.GetField("isPaused", instance)?.FieldType != typeof(bool) ||
            list.GetField("isCancellingPlayerDrivenCombatActions", instance)?.FieldType != typeof(bool) ||
            queues.GetMethod("GetQueue", instance, [typeof(ulong)])?.ReturnType != list)
            throw new InvalidDataException("OD pending-choice inspection unavailable for this game version.");
        var hooks = runtime.GetType("HBRGOSakiMod.Runtime.DriveVotes", true)!
            .GetNestedTypes(BindingFlags.NonPublic)
            .SelectMany(type => type.CustomAttributes)
            .Where(a => a.AttributeType.Name == "HarmonyPatch" && a.ConstructorArguments.Count == 2)
            .ToDictionary(a => (string)a.ConstructorArguments[1].Value!, a => (Type)a.ConstructorArguments[0].Value!);
        bool modern = manager.GetMethod("TryUndoReadyToEndTurn", instance) != null;
        if (modern)
        {
            var turn = manager.GetField("_turnState", instance)?.FieldType;
            if (runtime.GetType("HBRGOSakiMod.Runtime.TurnSignal") == null ||
                turn?.GetProperty("ReadyLock", instance)?.PropertyType != typeof(System.Threading.Lock) ||
                turn.GetProperty("PlayersThatCannotUnEndTurn", instance)?.PropertyType != typeof(HashSet<>).MakeGenericType(player) ||
                turn.GetProperty("EndTurnSignalSource", instance)?.PropertyType.GetMethod("TrySetResult") == null)
                throw new InvalidDataException("Missing per-turn vote state or signal.");
        }
        foreach (string method in new[] { "AfterAllPlayersReadyToEndTurn", "HandlePlayerDeath",
            "Reset", modern ? "TryUndoReadyToEndTurn" : "UndoReadyToEndTurn", "SetReadyToEndTurn" })
            if (!hooks.TryGetValue(method, out var type) || type != manager || type.GetMethod(method, instance) == null)
                throw new InvalidDataException($"Missing OD integration point: {method}");
        var vote = manager.GetMethod("SetReadyToEndTurn", instance)!.GetParameters();
        if (vote[0].ParameterType != player || vote[0].Name != "player" || vote[1].Name != "canBackOut" ||
            manager.GetMethod("AfterAllPlayersReadyToEndTurn", instance)!.ReturnType != typeof(Task) ||
            api.GetMethod("CanStart", [player, typeof(int)])?.ReturnType != typeof(bool) ||
            api.GetMethod("Start")?.ReturnType != typeof(Task))
            throw new InvalidDataException("Incompatible OD command or turn signature.");
        Console.WriteLine("PASS  OD action queues and five native turn hooks");
    }
}
