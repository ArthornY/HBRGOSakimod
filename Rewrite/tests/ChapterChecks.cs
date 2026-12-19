using System.Reflection;
using HBRGOSakiMod.Chapter;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.World;

namespace HBRGOSakiMod.Tests;

internal static class ChapterChecks
{
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Chapter four • " + detail);
    }

    internal static void ValidateHost(Assembly runtime)
    {
        var restore = runtime.GetType("HBRGOSakiMod.Runtime.ChapterHost", true)!
            .GetMethod("RestoreRooms", BindingFlags.Static | BindingFlags.NonPublic)!;
        var act = restore.GetParameters().Single().ParameterType;
        var id = act.GetProperty("Id")!;
        var rooms = act.GetProperty("SerializableRooms")!;
        var queues = new[] { "EventIds", "NormalEncounterIds", "EliteEncounterIds" }
            .Select(name => rooms.PropertyType.GetProperty(name)!).ToArray();

        object Restore(string entry, object? events)
        {
            var save = Activator.CreateInstance(act)!;
            var data = Activator.CreateInstance(rooms.PropertyType)!;
            id.SetValue(save, Activator.CreateInstance(id.PropertyType, "ACT", entry));
            rooms.SetValue(save, data);
            queues[0].SetValue(data, events);
            restore.Invoke(null, [save]);
            return data;
        }

        var existing = Activator.CreateInstance(queues[0].PropertyType)!;
        var fourth = Restore("HBRGO_ACT_FOUR", existing);
        Check(ReferenceEquals(queues[0].GetValue(fourth), existing), "keep saved fourth act events");
        Check(queues.Skip(1).All(p => p.GetValue(fourth) is System.Collections.IList { Count: 0 }),
            "restore omitted fourth act encounters");
        var empty = Restore("HBRGO_ACT_FOUR", null);
        Check(queues.All(p => p.GetValue(empty) is System.Collections.IList { Count: 0 }), "empty fourth act queues");
        var other = Restore("UNDERDOCKS", null);
        Check(queues.All(p => p.GetValue(other) == null), "leave unrelated acts alone");
        Console.WriteLine("PASS  Fourth act room queues on reload");
    }

    internal static void Run()
    {
        Check(Journey.RedesignLocked, "Workshop balance lock");
        Floor();
        Boss();
        Check(Journey.Path.SequenceEqual([Stop.Ancient, Stop.Shop, Stop.RestSite, Stop.RestSite, Stop.Boss]), "map nodes");
        Check(Journey.Extend(true,true,false,false,2,3), "append on standard victory");
        Check(!Journey.Extend(true,true,false,true,3,4) && !Journey.Extend(true,true,false,false,1,3) &&
            !Journey.Extend(false,true,false,false,2,3) && !Journey.Extend(true,false,false,false,2,3) &&
            !Journey.Extend(true,true,true,false,2,3), "eligibility");
        foreach (var id in new[] { Journey.Hand, Journey.Skull })
            Check(Bestiary.Groups.Any(g => g.Id == id && g.Act == 4 && g.Room == "Boss"), id);
        var fresh = new Progress();
        Check(fresh.Boss(false, true) == Journey.Hand && !fresh.ThirtyA && !fresh.Narara, "first encounter");
        var first = fresh.Defeat(true, Traveler.ThirtyOneO);
        Check(first.ThirtyA && first.ForceSkull && !first.Narara, "31O unlock");
        Check(first.Boss(true,true) == Journey.Hand && first.Start(true) == first, "co-op preserves forced choice");
        Check(first.Boss(false,false) == Journey.Skull, "first skull encounter");
        var later = first.Start(false);
        Check(!later.ForceSkull && later.Boss(false,true) == Journey.Skull && later.Boss(false,false) == Journey.Hand,
            "unlocked pool");
        Check(!later.Defeat(true,Traveler.ThirtyOneO).ForceSkull, "no repeated forced encounter");
        var door = later.Defeat(false, Traveler.ThirtyA);
        Check(door.Narara && Journey.Finish(true,true,false,later.Narara,false) == Ending.Architect,
            "first unlock defers door");
        Check(Journey.Finish(true,true,false,door.Narara,false) == Ending.Door &&
            Journey.Finish(true,false,false,true,true) == Ending.Architect, "door routing");
        Check(Journey.Finish(true,true,true,true,false) == Ending.Architect &&
            Journey.Finish(false,true,false,true,false) == Ending.Normal &&
            Journey.Finish(true,false,false,true,false) == Ending.Normal, "no recursive transitions");
    }

    private static void Floor()
    {
        Check(!FloorNumber.ShouldFetch(false,true,false,null), "consent defaults to off");
        Check(!FloorNumber.ShouldFetch(true,false,false,null), "co-op lookup disabled");
        Check(!FloorNumber.ShouldFetch(true,true,true,null), "replays never fetch");
        Check(!FloorNumber.ShouldFetch(true,true,false,70123), "injected value wins");
        Check(FloorNumber.ShouldFetch(true,true,false,null), "single-player opt in");
        Check(FloorNumber.Read("""{"vrows":"65500","data":[{"lou":53997},{"lou":"54003"},{"lou":123}]}"""u8) == 54003,
            "highest public floor takes precedence");
        Check(FloorNumber.Read("""{"page":{"vrows":"43211"}}"""u8) == 43210, "response with count only");
        Check(FloorNumber.Read("""[{"lou":-5},{"lou":"not a number"},{"vrows":1},{"lou":3.14}]"""u8) == null,
            "ignore invalid and fractional data");
        Check(FloorNumber.Read("""{"messages":[{"text":"lou 11111","count":50000}]}"""u8) == null, "ignore post contents");
        Check(FloorNumber.Read("""{"lou":79999,"""u8) == null, "reject truncated data");
        Check(FloorNumber.Read(new byte[FloorNumber.MaximumBytes + 1]) == null, "bounded response");
    }

    private static void Boss()
    {
        Check(Narara.Floor(null) == 53997 && Narara.Floor(0) == 53997 && Narara.Floor(62010) == 62010, "floor input");
        Check(Narara.MoneyDamage(109) == 59 && Narara.MoneyDamage(0) == 1, "gold attack");
        var office = new Narara();
        for (var i = 0; i < 6; i++)
        {
            Check(!office.Manual(5) && !office.HitOnce(), "per-player counter");
            if (i == 3) office.Begin();
        }
        Check(office.UntilGift(6) == 7 && office.Manual(5), "other player's counter is independent");
        Check(office.HitOnce() && office.Rage == 15 && office.WorkHits(8) == 4 && office.WorkHits(9) == 5,
            "pressure skips opening moves");
        office.Advance();
        Check(office.Next == Workday.Update && office.WorkHits(9) == 7,"work penalty is consumed");
        office.Advance();
        office.Advance(2);
        Check(office.Sleep == 2 && office.UntilGift(5) == 7 && office.Pressure == 0,"off work");
        office.Advance();
        office.Advance();
        Check(office.Next == Workday.Refusal && office.Rage == 15,"natural wake");

        var shell = new Narara();
        shell.Initialize(101);
        var state = Combatant.Enemy(101, 100, EncounterTier.Boss);
        HitResult Strike(int size, int contest = 0)
        {
            var hit = shell.Settle(state, state.TakeHit(new Hit(size)), contest, true);
            state = hit.After;
            return hit;
        }
        Check(Strike(200,-1).Settled == 0, "nullified");
        Check(Strike(40).DpDamage == 30 && state.Dp == 70, "layer mitigation");
        Check(Strike(10000).DpDamage == 169 && state.Dp == 1 && shell.Layers == 2 && !shell.EndTurn,
            "one layer per hit");
        Check(!Strike(4).BrokeDp && shell.Layers == 1 && state.Dp == 98, "carry over into next DP");
        Check(Strike(200).BrokeDp && shell.LastDpTriggered && shell.EndTurn && shell.Sleep == 0,
            "break last shell and force turn");
        Check(Strike(500).Settled == 0, "remaining hits cancelled");
        shell.Begin();
        Check(Strike(20,1).HpDamage == 26 && state.Hp == 75, "contest victory bounded by HP layer");
        Check(shell.ObserveHp(75,101,true) && shell.Lives == 3 && shell.HealLimit(101) == 75, "HP healing ceiling");
        Check(shell.HealLimit(131) == 105 && Strike(300).Settled == 0, "max increases keep spent layers");
        shell.Begin();
        Check(Strike(500).HpDamage == 25 && state.Hp == 50, "new turn can clear next layer");
    }
}
