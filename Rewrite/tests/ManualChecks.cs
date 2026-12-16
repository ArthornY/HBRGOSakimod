using System.Reflection;
using System.Text;
using HBRGOSakiMod.Senses;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;

namespace HBRGOSakiMod.Tests;

internal static class ManualChecks
{
    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
    // Keep reflection confined to the test process. Nothing here opens a scene or patches a method.
    internal static void ValidateHost(Assembly runtime)
    {
        static Type Patch(Type adapter, string method)
        {
            var patch = adapter.CustomAttributes.Single(a => a.AttributeType.Name == "HarmonyPatch");
            Require((string)patch.ConstructorArguments[1].Value! == method, "unexpected manual patch");
            return (Type)patch.ConstructorArguments[0].Value!;
        }
        Type Model(string name) => runtime.GetType("HBRGOSakiMod.Runtime." + name, true)!;
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
        const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var rewards = Patch(Model("ManualProceed"), "OnProceedButtonPressed");
        var method = rewards.GetMethod("OnProceedButtonPressed", instance)!;
        var prefix = Model("ManualProceed").GetMethod("Prefix", hidden)!.GetParameters();
        Require(method.GetParameters().Single().ParameterType == prefix[1].ParameterType &&
            rewards.GetField("_isTerminal", instance)?.FieldType == prefix[2].ParameterType &&
            rewards.GetField("_runState", instance)?.FieldType == prefix[3].ParameterType, "manual proceed hook");
        var linked = Patch(Model("ManualRewardButtons"), "Reload");
        Require(linked.GetMethod("Reload", instance) != null &&
            linked.GetMethod("GetReward", instance)?.GetParameters().Length == 0 &&
            linked.GetField("_rewardContainer", instance)?.FieldType.Name == "Control", "fragment button hook");
        var shop = Patch(Model("AddManualShelf"), "Initialize");
        Require(shop.GetMethod("Initialize", instance) != null &&
            shop.GetProperty("Inventory", instance)?.PropertyType.GetProperty("Player") != null,
            "merchant shelf hook");
        var overlay = Model("ManualOverlay");
        Require(overlay.GetInterfaces().Any(type => type.Name == "IOverlayScreen") &&
            overlay.GetConstructor(Type.EmptyTypes) != null, "manual overlay");
        foreach (var page in new[] { "Home", "Senses", "Fragments", "Equipment", "Workshop", "Glossary",
            "Cannons", "History", "Stock" })
            Require(overlay.GetMethod("Draw" + page, instance) != null, "phone screen " + page);
        var phone = Model("ManualArt");
        foreach (var (key, folder) in new[] { ("Phone", "hbr_manual_phone"), ("Equipment", "hbr_equipment"),
            ("Dice", "hbr_fate_dice") })
            Require(phone.GetField(key, hidden)?.GetRawConstantValue() as string == $"res://images/ui/{folder}/",
                "phone texture root " + key);
        foreach (string name in new[] { "Allocate", "Fragments" })
            Require(Model("ManualActions").GetField(name, hidden)?.FieldType.Name.StartsWith(
                "RitsuLibManagedNetActionDescriptor", StringComparison.Ordinal) == true, "manual request " + name);
        foreach (string property in new[] { "HbrFateDiceData", "SixSensePoints", "MemoryGardenUpgradePoints",
            "MemoryGardenUpgradeRewardedRooms" })
        {
            var field = Model("Ketsu").GetProperty(property, instance);
            Require(field?.GetSetMethod(true) != null && field.CustomAttributes.Any(a =>
                a.AttributeType.Name.StartsWith("SavedProperty", StringComparison.Ordinal)), "Ketsu restore " + property);
        }
        Console.WriteLine("PASS  Manual hooks, network descriptors and inherited save fields");
    }

    public static void Run()
    {
        var initial = new SenseRun(points: 21, revision: 17);
        var preview = new Allocation(17, new(1, 2, 3, 4, 5, 6));
        byte[] payload = AllocationMessage.Encode(preview);
        Require(Encoding.UTF8.GetString(payload) == """{"Revision":17,"Increases":[1,2,3,4,5,6]}""", "allocation payload");
        Require(AllocationMessage.Decode(payload) == preview, "attribute order");
        string[] rejected = ["[]", "null", """{"Revision":1}""", """{"Increases":[1,0,0,0,0,0]}""",
            """{"Revision":0,"Increases":[1,0,0,0,0,0,0]}""", """{"Revision":0,"Increases":[1,0,-1,0,0,0]}""",
            """{"Revision":0,"Increases":[0,0,0,0,0,0]}""", """{"Revision":-1,"Increases":[1,0,0,0,0,0]}""",
            """{"Revision":0,"Increases":[1,0,0,100,0,0]}"""];
        foreach (var invalid in rejected)
            Require(AllocationMessage.Decode(Encoding.UTF8.GetBytes(invalid)) == null, "reject malformed allocation");
        var applied = initial.TryAllocate(preview.Revision, preview.Delta)!;
        Require(applied.Points == 0 && applied.Levels == preview.Delta && applied.Revision == 18 &&
            applied.TryAllocate(preview.Revision, preview.Delta) == null, "spend exactly once");

        var payout = initial.BeginCombat().Queue(5).Win(Victory.Boss, _ => 0);
        Require(payout.Points == initial.Points + 9 && payout.Pending == 0 &&
            payout.Win(Victory.Boss, _ => throw new InvalidOperationException("duplicate payout")) == payout,
            "pending and boss rewards are credited once");

        var ledger = new GardenProgress(0, 11, 0, 0, "").ObserveDeck(17);
        Require(ledger.Balance == 2 && ledger.ObserveDeck(11).ObserveDeck(17) == ledger, "deck high water");
        var spent = (ledger with { Balance = 0 }).ObserveDeck(20);
        Require(spent.Balance == 1 && spent.PaidTier == 3, "only newly earned tiers");
        var camp = FateRoom.Key(0, (1, 5), 2, "RestSite", null);
        Require(camp == "0:1:5:0:RestSite:" && FateRoom.Key(0, (1, 5), 3, "RestSite", null) == camp, "camp key");
        var boss = FateRoom.Key(0, (1, 8), 1, "Boss", "ABC");
        var after = ledger.Visit(camp, 1).Visit(boss, 2);
        Require(after.Balance == 5 && after.Visit(camp, 1).Visit(boss, 2) == after, "stable room receipts");
        var room = new FateRoom(38, boss);
        var offer = room.Rewards(FateRun.Start(), true);
        var pick = offer.Choices[0];
        var ticket = new FragmentTicket(offer.Receipt, pick.Info().Key);
        var restored = FragmentTicket.Load(ticket.Save());
        Require(restored == ticket && FragmentTicket.Load("bad json") == null &&
            FragmentTicket.Load((ticket with { Fragment = "UNKNOWN" }).Save()) == null, "saved reward");
        var request = restored!.Request()!;
        var state = FateRun.Load(offer.State.Save());
        var replayed = room.Rewards(state, true);
        Require(replayed.Choices.SequenceEqual(offer.Choices), "reload same three choices");
        Require(request.Apply(state, true, replayed).State == state, "claim during combat");
        var won = request.Apply(state, false, replayed).State;
        Require(won.Owns(pick) && won.Claimed.Contains(offer.Receipt) &&
            request.Apply(won, false, replayed).State == won, "only one choice granted");
        var merchant = new FateRoom(38, "0:4:1:1:Shop:");
        var item = merchant.Stock(won)[0];
        var purchase = new FateRequest(FateOperation.Buy, item.Id, ShopKey: merchant.Identifier);
        Require(purchase.Apply(won, true, shop: merchant, gold: 500).GoldSpent == 0, "stale purchase");
        var paid = purchase.Apply(won, false, shop: merchant, gold: item.Price);
        Require(paid.GoldSpent == item.Price && paid.State.Owns(item.Id) &&
            purchase.Apply(FateRun.Load(paid.State.Save()), false, shop: merchant, gold: 500).GoldSpent == 0,
            "do not charge after reload");
    }
}
