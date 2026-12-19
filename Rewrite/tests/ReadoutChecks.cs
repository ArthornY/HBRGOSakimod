using System.Text.Json;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Tests;

internal static class ReadoutChecks
{
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }

    private static void Reject(Action decode)
    {
        try { decode(); }
        catch (JsonException) { return; }
        throw new InvalidOperationException("Accepted an invalid command.");
    }

    public static void Run()
    {
        var state = new Fighter(0);
        var budget = new PartyBudget(1, 2);
        var meter = new Meter(2).Credit(487);
        var empty = CombatReadout.Read(state, meter, budget);
        Check(!empty.CanSwitch(true) && !empty.CanSwitch(false), "no sword activation at zero hearts");
        Check(empty.Segment(1) == 1 && empty.Segment(2) == 1 && empty.Segment(3) == .435m,
            "multiplayer gauge units");
        Check(empty.CanChoose(1) && !empty.CanChoose(2) && !empty.CanChoose(3), "shared quota gates levels");
        var order = SwordOrder.Read("{\"Open\":true}"u8);
        Check(!order.Accepts(false, false, 1) && order.Accepts(true, false, 1)
            && !order.Accepts(true, true, 1), "late or repeated sword request");
        Check(SwordOrder.Read("{\"Open\":false}"u8).Accepts(true, true, 0), "close empty mode");
        Reject(() => SwordOrder.Read("{}"u8));
        Reject(() => SwordOrder.Read("{\"Open\":false,\"Open\":true}"u8));
        Reject(() => DriveOrder.Read("{\"Level\":1}"u8));
        Reject(() => DriveOrder.Read("{\"Level\":4,\"OwnerNetId\":1}"u8));
        var request = DriveOrder.Read("{\"Level\":2,\"OwnerNetId\":33}"u8);
        string[] roster = ["12","33"];
        Check(request.FindOwner(roster, ulong.Parse, x => x != "33") == null &&
            request.FindOwner(roster, ulong.Parse, _ => true) == "33", "eligible teammate only");
        state.Apply(new(Card.SwordheartClarity, 1));
        state.GainHearts(7);
        state.OpenSword();
        state.SpendHearts(4);
        var active = CombatReadout.Read(state, meter.Begin(budget, 1)!.Value.Meter, budget);
        Check(active is { Spent: 4, Hearts: 10, Maximum: 14, Sword: true } && !active.CanChoose(1),
            "readout accounts for clarity, upkeep and active OD");
        Check(empty.Hearts == 0 && !empty.Sword, "immutable UI snapshot");

        var foe = Combatant.Enemy(30, 10).GainBlock(2);
        var impact = foe.TakeHit(new Hit(50));
        var broken = impact.After.GainDestruction(10);
        Check(ProtectionReadout.Read(impact.After) is { Visible: false, DestructionCaption: "100.0/150.0%" },
            "show destruction as soon as DP breaks");
        Check(ProtectionReadout.Read(broken) is { Broken: 2, Fill: 0, Visible: false, DestructionCaption: "110.0/150.0%" },
            "destruction above HP does not restore an empty DP gauge");
        Check(ProtectionReadout.Read(broken.TickBreak()) is { Visible: false, DestructionCaption: "110.0/150.0%" } &&
            ProtectionReadout.Read(broken.TickBreak().TickBreak()) is { Broken: 0, Fill: 1, Visible: true, DestructionCaption: null },
            "enemy gauge returns and destruction clears when break ends");
        Check(ProtectionReadout.Read(foe.ConfigureDestruction(25, true).GainDestruction(7.5m))
            is { Visible: true, Broken: 0, DestructionCaption: "107.5/350.0%" },
            "destruction through active DP uses the updated cap");
        var depleted = Combatant.Player(35).SpendDp(70);
        Check(ProtectionReadout.Read(depleted) is { Visible: false, DestructionCaption: null } &&
            ProtectionReadout.Read(depleted.ReviveDp()) is { Current: 21, Fill: .3m, Visible: true },
            "hide depleted player DP until revived");
        Check(!ProtectionReadout.Read(Combatant.Enemy(30, 0)).Visible, "no gauge without DP");
        Check(ProtectionReadout.Read(Combatant.Player(35).RecoverDp(20, ceilingPercent: 120).After)
            is { Current: 84, Overcharged: true, Fill: 1, Visible: true }, "overcharge clamps only the fill");
        var totals = new DamageTotals().Add(impact);
        Check(totals is { Dp: 10, Hp: 0, Block: 2, Settled: 12 }, "history excludes overflow");
        var log = new PlayHistory();
        var damage = PlayDamage<string>.Begin("A", log.Track(2, "attack"))!;
        var snapshot = log.Revision;
        damage.Add(1);
        damage.Add(12);
        damage.Leave(Task.CompletedTask).GetAwaiter().GetResult();
        log.Track(3, "skill");
        Check(log.Revision > snapshot && log.DamageCount == 2 && log.Count == 0 &&
            log.DamagePage(0, 1).Single() == new CardTotal(3, "skill", 0) &&
            log.DamagePage(1, 5).Single() == new CardTotal(2, "attack", 13), "card totals separate from roll history");
        var dice = new SoulDice(() => 37);
        for (int i = 1; i <= 13; i++) log.Add(new(i, "TEST", dice.Roll(new(CardKind.Attack)), totals));
        Check(log.Page(6, 6).Select(p => p.Round).SequenceEqual([7,6,5,4,3,2])
            && log.Page(12, 6).Single().Round == 1 && log.Latest?.Round == 13, "history ordering");
    }
}
