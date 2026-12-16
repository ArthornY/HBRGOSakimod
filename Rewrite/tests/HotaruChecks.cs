using System.Reflection;
using System.Text.Json;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Senses;
using static HBRGOSakiMod.Hotaru.Move;
using static HBRGOSakiMod.Hotaru.Gun;
using static HBRGOSakiMod.Overdrive.CardKind;

namespace HBRGOSakiMod.Tests;

internal static class HotaruChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("Hotaru " + message);
    }

    public static void Run()
    {
        using var data = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"contracts/steam.json")));
        var rows = data.RootElement.GetProperty("cards").EnumerateArray()
            .Where(c => c.GetProperty("id").GetString()!.StartsWith("HOTARU_",StringComparison.Ordinal)).ToArray();
        var sheets = Library.All;
        Check(sheets.Count == 87 && sheets.Count(s => !s.Legacy) == 84, "pool size");
        Check(sheets.Select(s => s.Id).SequenceEqual(Enum.GetValues<Move>()), "one rule for each move");
        Check(sheets.Select(s => s.Key).SequenceEqual(rows.Select(c => c.GetProperty("id").GetString())), "Steam order and IDs");
        foreach (var (sheet, row) in sheets.Zip(rows))
        {
            Check(row.GetProperty("pools")[0].GetString() == (sheet.Legacy ? "Deprecated" : "Hotaru"), sheet.Key);
            Check(sheet.Cost + sheet.CostUpgrade >= 0 && sheet.Cost <= 3, sheet.Key + " cost");
            Check(sheet.Values.Select(v => v.Name).Distinct().Count() == sheet.Values.Length, sheet.Key + " variable");
            Check(sheet.Values.All(v => v.Normal >= 0 && v.Read(true) >= 0),sheet.Key + " upgrade");
            if (sheet.Kind == Attack) Check(sheet.Values.Any(v => v.Name == "Damage"),sheet.Key + " base damage");
            if (sheet.Kind == Power) Check(sheet.Target == Aim.Self,sheet.Key + " power target");
        }
        Check(!Roster.Hotaru.Selectable && Roster.Hotaru.Cards.All(id => sheets.Any(s => s.Key == id && s.Grade == Rank.Basic)),
            "locked character and starting deck");
        Check(sheets.Where(s => s.X).Select(s => s.Id).SequenceEqual([EchoesUnfinished,ExtendedCoda]),"X cards");
        Check(Library.ByMove[Strike]["Damage",false] == 6 && Library.ByMove[Strike]["Damage",true] == 9 &&
            Library.ByMove[Defend]["Block",true] == 8 && Library.ByMove[Charge]["ExtraTriggers",true] == 2,"initial upgrades");
        Check(Library.ByMove[SeeYouAgain] is { RetainOnUpgrade:true, Exhaust:true } && Library.ByMove[OneVoiceEnough].Exhaust &&
            Library.ByMove[MyHappiness].CostUpgrade == -1 && Library.ByMove[Stimulate].Target == Aim.Either,"keywords and targets");
        UpgradeAndRetire();
        Phases();
        Actions();
        Timing();
    }

    private static void Maximize(Battery b, Gun g)
    {
        for (int level = 0; level < 7; level++)
        {
            Check(b.Upgrade(g,level,1),$"buy {g} {level}");
            Check(!b.Upgrade(g,level,1),"reject stale purchase");
        }
        Check(!b.Upgrade(g,7,1) && b.Max(g) >= 120 && b.Offer(g) && !b.Offer(g),"one retirement offer");
    }

    private static void UpgradeAndRetire()
    {
        var run = new Battery();
        Check(!run.Upgrade(Coffin,0,0) && !run.Retire(Coffin,Retirement.Sacrifice),"payment and retirement prerequisite");
        Check(run.Wear("boss",4) && !run.Wear("boss",4),"wear once per room");
        run.Critical(Happiness);
        Check(run.Soul(Happiness) == 47 && run.Max(Happiness) == 51 && run.Soul(Coffin) == 46,"critical applies to one gun");
        Maximize(run,Happiness);
        Check(run.Soul(Happiness) == 117,"wear retained through upgrades");
        Check(run.Retire(Happiness,Retirement.Sacrifice) && !run.Retire(Happiness,Retirement.Redemption),"retire once");
        Check(run.Permanent == 117 && run.First == 0 && run.Fate(Happiness) == Retirement.Sacrifice &&
            run.Sign < 0 && run.FinalDamage == 2 && run.FinalHits(false) == 1 && run.Max(Endgame) == 60,"sacrifice");
        run.Shift(10);
        Check(run.Soul(Happiness) == 117 && run.Soul(Coffin) == 50,"rest only active cannons");
        Maximize(run,Coffin);
        run.Retire(Coffin,Retirement.Redemption);
        Check(run.FinalDamage == 0 && run.Sign == 0 && !new Wing().Available(Endgame,run),"tie hides final cannon");
        Maximize(run,Absolution);
        run.Retire(Absolution,Retirement.Redemption);
        Check(run.FinalDamage == 6 && run.FinalHits(true) == 2 && run.FinalHits(false) == 0 && run.Max(Endgame) == 80,
            "redemption factorial and Absolution extra hit");
        var end = new Battery();
        foreach (var gun in Battery.Originals)
        {
            Maximize(end,gun);
            end.Retire(gun,Retirement.Sacrifice);
        }
        Check(end.Count == 5 && end.FinalDamage == 242 && end.FinalHits(true) == 1 &&
            end.FinalHits(false) == 1 && end.Rainbow == 6 && end.Permanent == 600,"five sacrifices");
        var recalled = new Wing();
        recalled[Happiness].RecalledUpgradeLevel = 4;
        recalled[Happiness].RecalledSoulPercent = 90;
        recalled.Gain(Happiness,end);
        Check(recalled.Available(Happiness,end) && recalled.Soul(Happiness,end) == 91 &&
            end.Lost(Happiness) && !new Wing().Available(Happiness,end),"recall belongs to one battle");
    }

    private static void Phases()
    {
        var run = new Battery();
        var wing = new Wing();
        var keys = Battery.Originals;
        wing[Coffin].Charge(2);
        wing[Contest].Charge(1);
        var opening = wing.Schedule(run,keys,Phase.Start).ToArray();
        Check(opening.SequenceEqual([new(Coffin,false),new(Longing,false),new(Absolution,false),
            new(Coffin,true),new(Coffin,true)]),"opening round robin");
        Check(wing[Contest].PendingActionRepeats == 1,"ineligible charges stay pending");
        var closing = wing.Schedule(run,keys,Phase.End).ToArray();
        Check(closing.Select(x => x.Gun).SequenceEqual([Happiness,Contest,Longing,Absolution,Contest]),"closing order");
        Check(wing.Schedule(run,keys,Phase.Activate).Count() == 5,"charges consumed once");
        var selected = Wing.Pick(keys,5,_ => 0);
        Check(selected.SequenceEqual(keys) && Wing.Pick([Coffin,Coffin],2,_ => 0).Length == 1,"distinct critical selection");
        Check(wing.Plan(Happiness,Phase.End,run).Growth && wing.Plan(Coffin,Phase.Start,run).Block == 4 &&
            wing.Plan(Absolution,Phase.Start,run) == new Intent(3,1,0) &&
            wing.Plan(Absolution,Phase.End,run) == new Intent(1,2,0),"base intents");
        wing[Longing].Charge(2);
        wing[Happiness].Grow();
        wing[Happiness].Grow();
        var loaded = Wing.Load(JsonSerializer.Serialize(wing));
        Check(loaded[Happiness].HappinessDamage == 3 && loaded[Happiness].NextHappinessIncrease == 3 &&
            loaded[Longing].Take() == 3 && loaded[Longing].Take() == 1,"battle serialization");
        Check(Wing.Load("{").Cannons.Length == 6,"invalid state fallback");
    }

    private static void Actions()
    {
        var run = new Battery();
        var wing = new Wing();
        var rhythm = new Rhythm();
        var firing = new Firing(run,wing,rhythm);
        Maximize(run,Happiness);
        Maximize(run,Contest);
        Maximize(run,Absolution);
        Maximize(run,Coffin);
        Check(wing.Plan(Happiness,Phase.Fire,run).Hits == 2 && wing.Plan(Contest,Phase.End,run).Hits == 2,
            "max cannon attacks");
        Check(firing.Block(Coffin,4,2,false,1) == 4 && firing.Block(Longing,3,1,false,1) == 2,"dexterity and final block");
        Check(firing.BaseDamage(Contest,wing.Plan(Contest,Phase.End,run),2,3,30) == 7,"contest scales with scars");
        Check(firing.ContestFactor(2,Contest) == 3 && firing.ContestFactor(2,Happiness) == 1,"contest scope");
        rhythm.Learn(MyIndulgence,true);
        var finish = wing.Plan(Absolution,Phase.End,run);
        Check(firing.Hits(Absolution,finish) == 6 && firing.BaseDamage(Absolution,finish,1,1,20) == 8,"indulgence and doom");
        rhythm.Learn(MyHappiness,false);
        firing.Propagate(Happiness,3);
        Check(wing[Happiness].Amplification == 0 && wing[Contest].Amplification == 50,"happiness amplification");
        wing[Happiness].NextHappinessIncrease = 5;
        firing.Settled(Happiness,1250,true);
        Check(wing[Happiness].Amplification == 1.25m && wing[Happiness].NextHappinessIncrease == 4,"happiness growth decay");
        run.Retire(Happiness,Retirement.Redemption);
        firing.Chain([Contest,Longing]);
        firing.Chain([Longing,Contest]);
        firing.Chain([Contest]);
        Check(wing[Contest].Amplification == 100 && wing[Longing].Amplification == 70,"simultaneous chains");
        Check(Firing.RollFactor(new Die(50,50,RollGrade.First),true,true) == 1.6m &&
            Firing.RollFactor(new Die(100,100,RollGrade.Critical),true,true) == 3m,"trusted roll and double amplification");
    }

    private static void Timing()
    {
        var rhythm = new Rhythm();
        foreach (var move in new[] { FingertipHabit, IncompleteChord, ConvergingFragments, LuckyFavor, ThirdKnock,
            SixSenseRemnants, BreathAfterMiss, FarewellInertia, StillCovered, ThreeBreaths }) rhythm.Learn(move,false);
        Check(rhythm.Habit(Coffin) == 2 && rhythm.Habit(Coffin) == 0 && rhythm.Habit(Longing) == 2 &&
            rhythm.Habit(Contest) == 0 && rhythm.Cover() == 6 && rhythm.Cover() == 0,"distinct activations");
        var miss = new Die(2,2,RollGrade.Miss);
        var crit = new Die(100,100,RollGrade.Critical);
        rhythm.Breathe(1,4);
        Check(rhythm.Manual(Attack,miss,false) == new CounterRewards(1,2,0,8,0,0),"miss, breathing and attack");
        Check(rhythm.Manual(Skill,crit,false) == new CounterRewards(2,1,1,0,0,1),"first critical rewards");
        Check(rhythm.Manual(Power,crit,false) == new CounterRewards(1,1,0,0,1,1),"third different kind");
        Check(rhythm.Manual(Power,crit,false) == default,"per-turn limits");
        Check(rhythm.Debuff(1,"weak",true) == (1,1,1) && rhythm.Debuff(1,"weak",true) == (0,0,0) &&
            rhythm.Debuff(2,"weak",true) == (0,1,1) && rhythm.CannonPercent == 15,"debuff scope");
        rhythm.SkillReduction = 1;
        rhythm.Manual(Skill,miss,false,true);
        Check(rhythm.SkillReduction == 1,"next non-X skill discount");
        rhythm.Manual(Skill,miss,false);
        Check(rhythm.SkillReduction == 0,"discount consumed");
        rhythm.Reset();
        Check(rhythm.Debuff(1,"weak",true) == (1,0,0) && rhythm.ManualPlays == 0 &&
            rhythm.Cover() == 6 && rhythm.Habit(Contest) == 2,"turn and battle memory");
    }

    public static void ValidateHost(Assembly runtime)
    {
        Type Find(string name) => runtime.GetType("HBRGOSakiMod.Runtime." + name,true)!;
        var all = runtime.GetExportedTypes();
        static string? Id(Type model) => model.CustomAttributes
            .SingleOrDefault(a => a.AttributeType.Name == "CustomIDAttribute")?.ConstructorArguments[0].Value as string;
        var classes = all.Where(t => t.IsSubclassOf(Find("HotaruCard")) && !t.IsAbstract).ToArray();
        Check(classes.Length == 87 && classes.Select(Id).ToHashSet().SetEquals(Library.All.Select(s => s.Key)),
            "host models and custom IDs");
        Check(all.Count(t => t.IsSubclassOf(Find("HotaruPet")) && !t.IsAbstract && Id(t) != null) == 6,"host cannon models");
        Check(Id(Find("HbrgoHotaru")) == Roster.Hotaru.Id,"host hero");
        var relics = (Type[])Find("HotaruContent").GetField("Relics",BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Check(relics.Length == 9 && relics.All(t => Id(t) != null),"host relics");
    }
}
