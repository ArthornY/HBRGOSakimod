using System.Text.Json;
using System.Reflection;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Shared;
using HBRGOSakiMod.Garden;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Tests;

internal static class GardenChecks
{
    private static void Check(bool value, string detail)
    {
        if (!value) throw new InvalidOperationException("Garden " + detail);
    }

    internal static void ValidateHost(Assembly runtime)
    {
        Type Find(string name) => runtime.GetType("HBRGOSakiMod." + name, true)!;
        const BindingFlags members = BindingFlags.NonPublic | BindingFlags.Static;
        var content = Find("Runtime.GardenContent");
        var types = (IReadOnlyList<Type>)content.GetProperty("Types", members)!.GetValue(null)!;
        var relics = (Type[])content.GetField("RelicTypes", members)!.GetValue(null)!;
        string Key(Type model) => (string)model.CustomAttributes.Single(a => a.AttributeType.Name == "CustomIDAttribute")
            .ConstructorArguments[0].Value!;
        using var spec = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/steam.json")));
        var expected = spec.RootElement.GetProperty("InternalRelicTypes").EnumerateArray().Select(e => e.GetString());
        Check(types.Select(Key).SequenceEqual(Gallery.All.Select(m => m.Key)), "actor ID order");
        Check(relics.Length == 14 && expected.ToHashSet().SetEquals(relics.Select(Key)), "internal relics");
        var contract = Find("Core.Integration.IHbrgoSakiPresentationProvider");
        var bridge = Find("Core.Integration.HbrgoSakiPresentationBridge");
        Check(contract.IsInterface && contract.GetMethod("OnRollResolved")?.GetParameters()[1].ParameterType == typeof(int) &&
            contract.GetMethod("PlayOverclockVoice")?.ReturnType == typeof(float?) &&
            contract.GetMethod("StopOverclockVoice")?.ReturnType == typeof(void) &&
            bridge.GetMethod("Register", [contract]) is { IsPublic: true, IsStatic: true }, "SoundPack provider contract");
        foreach (string name in new[] { "DeathSlug", "FlatHand", "RedCrimsonBossMonster", "SkullFeather" })
            Check(Find("Core.Models.Monsters." + name).IsAssignableFrom(Find("Runtime." + name)), name);
        Check(Find("Core.Models.Characters.HbrgoSaki31O").IsAssignableFrom(Find("Runtime.Hero31O")) &&
            Find("Core.Models.Relics.Ketsu").IsAssignableFrom(Find("Runtime.Ketsu")), "SoundPack character types");
        var hand = Find("Core.Models.Monsters.FlatHand");
        Check(hand.GetProperty("Respawns")?.PropertyType == typeof(int), "FlatHand phases");
        foreach (string name in new[] { "AfterAddedToRoom", "BeforeRemovedFromRoom", "OnDied" })
            Check(hand.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.DeclaredOnly) != null, "SoundPack patch " + name);
        Check(Key(Find("Runtime.KozueSpiritPower")) == "KOZUE_SPIRIT_POWER" &&
            Key(Find("Runtime.KozueSpiritShellPower")) == "KOZUE_SPIRIT_SHELL_POWER" &&
            Key(Find("Runtime.BoostUpExtraTurnPower")) == "BOOST_UP_EXTRA_TURN_POWER" &&
            Key(Find("Runtime.BoostUpFormDamagePower")) == "BOOST_UP_FORM_DAMAGE_POWER", "summon and Boost Up powers");
        var battle = Find("Runtime.GardenBattle");
        var game = Activator.CreateInstance(battle, nonPublic: true)!;
        const BindingFlags live = BindingFlags.Instance | BindingFlags.NonPublic;
        void Set(string key, object v) => battle.GetField(key, live)!.SetValue(game, v);
        int Count(string key) => (int)battle.GetField(key, live)!.GetValue(game)!;
        void Enter(bool extra) => battle.GetMethod("StartTurn", live)!.Invoke(game, [extra]);
        void Return() => battle.GetMethod("LeaveInserted", live)!.Invoke(game, []);
        Enter(false);
        Set("TurnUp", 15);
        Set("Attacks", 4);
        Set("Cards", 5);
        Set("FormationTurns", 3);
        Set("ProtectionTurns", 2);
        Set("Combo", 2);
        Enter(true);
        Check(Count("Turn") == 1 && Count("Cards") == 0 && Count("Attacks") == 0 &&
            Count("TurnUp") == 0 && Count("FormationTurns") == 3 && Count("ProtectionTurns") == 2,
            "inserted turn isolated from active hand");
        Set("Cards", 2);
        Set("Combo", 0);
        Set("Morale", 3);
        Return();
        Return();
        Check(Count("Turn") == 1 && Count("Cards") == 5 && Count("Attacks") == 4 && Count("TurnUp") == 15 &&
            Count("Morale") == 3 && Count("Combo") == 0, "ordinary counters restored and charges consumed once");
        Enter(false);
        Check(Count("Turn") == 2 && Count("FormationTurns") == 2 && Count("ProtectionTurns") == 1 &&
            Count("Cards") == 0 && Count("Attacks") == 0, "resume timed buffs");
        Console.WriteLine("PASS  Garden binding order, inserted turns, internal relics and optional SoundPack API");
    }

    internal static string? AssetDirectory { get; set; }

    private static void Stories(RosterSet roster)
    {
        const string sample = """
            {"schemaVersion":1,"characterId":"anon","presentation":{"background":"res://images/01.png"},
            "segments":[{"level":1,"perspectives":["31o","hotaru"],"lines":[{"kind":"narration","text":"序"}]},
            {"level":1,"perspectives":["30a"],"lines":[{"kind":"dialogue","text":"好","voice":"VB007"}]}]}
            """;
        var story = Recollection.Parse("anon", sample);
        Check(story.Find(1, "31O")?.Lines.Single().Text == "序" && story.Find(1, "30a")?.Lines.Single().Voice == "VB007"
            && story.Find(2, "hotaru") == null, "story perspectives");
        try
        {
            Recollection.Parse("anon", sample.Replace("30a", "31o"));
            Check(false, "overlapping scenes");
        }
        catch (InvalidDataException) { }
        RecollectionChecks.Run();
        Check(LanguagePrank.Active(1, 1000, _ => throw new InvalidOperationException()) &&
            !LanguagePrank.Active(0, 1000, _ => 0) && !LanguagePrank.Active(1, 0, _ => 0) &&
            LanguagePrank.Active(1, 1, _ => 0) && !LanguagePrank.Active(1, 1, _ => 1), "31X trigger");
        var words = new LanguagePrank(new() { ["一"] = ["one"] });
        const string protectedText = "[img]res://一.png[/img] [gold]一[/gold] {一} 42";
        Check(words.Render(protectedText, 7, 3) == "[img]res://一.png[/img] [gold]one[/gold] {一} 42", "31X markup");
        var sounds = new SoundIndex(new() { ["unsafe"] = new("res://sounds/../file.ogg", 44100, null, null) });
        Check(sounds.Resolve("unsafe") == null && sounds.Resolve("../cue") == null &&
            sounds.Resolve("VB007") == "res://sounds/thirty_one_a_cutin/VB007.ogg", "sound source filtering");
        // Allow a source-only checkout. If a data tree is present, validate the full live catalog.
        if (AssetDirectory is not { } data) return;
        T Read<T>(string key) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(data, key + ".json")), Recollection.Json)!;
        var dictionary = Read<LanguagePrank>("thirty_one_x_character_glossary");
        Check(dictionary.Entries.Count > 0 && dictionary.Render("一", 7, 3) != "一", "31X multilingual table");
        var lines = Read<Chatter>("thirty_one_a_cutin");
        var index = Read<SoundIndex>("story_audio");
        Check(lines.Lines.Length > 0 && lines.Chains.Length > 0 && index.Cues.Values.All(c => c.Valid), "cut-in data");
        foreach (var actor in Gallery.All.Where(m => m.BelongsTo(Squad.A31)))
        {
            var dialog = lines.Pick(actor.Id, roster, false, n => n - 1);
            Check(dialog.Length > 0 && dialog[0].Speaker == actor.Id && dialog[0].Ready, actor.Name + " cut-in");
        }
        Console.WriteLine($"      {lines.Lines.Length} voice lines, {lines.Chains.Length} exchanges, {index.Cues.Count} story cues");
    }

    private static void Support()
    {
        Check(SpiritStats.Eligible("SmallHopper", true) && !SpiritStats.Eligible("SmallHopper", false) &&
            !SpiritStats.Eligible("ToughEgg", true) && !SpiritStats.Eligible("RedCrimson", true) &&
            !SpiritStats.Eligible("BattleFriendV2", true), "spirit selection");
        Check(SpiritStats.Summon(101, default) == new SpiritStats(30, 6, 0, 0) &&
            SpiritStats.Summon(1, default).Hp == 1, "spirit base scaling");
        var enhanced = SpiritStats.Summon(199, Skills.Read([0, 5, 6]));
        var amplified = enhanced.Empower(new Hit(10) { AttackPercent = 12, TemporaryPercent = 4 });
        Check(enhanced.Hp == 119 && enhanced.Dp == 23 && amplified.AttackPercent == 27 &&
            amplified.TemporaryPercent == 19, "spirit health and separate auras");
        Check(SpiritStats.Deflect(6, 4, 4, false) == (6, 4m) &&
            SpiritStats.Deflect(6, 5, 2, false) == (3, 5m) &&
            SpiritStats.Deflect(3, 22, 1, false) == (0, 22m) &&
            SpiritStats.Deflect(0, 22, 1, false) == (0, 1m) &&
            SpiritStats.Deflect(6, 10, 0, true) == (6, 0m), "spirit block, break and bypass");
        Technique[] cards = [Technique.MimicFullBodyShot, Technique.MimicThunderGale, Technique.FocusedShot];
        Check(BoostUp.Dominant(cards).SequenceEqual([Requirement.Bow, Requirement.Dual]) &&
            BoostUp.Dominant([]).Length == 0, "Boost Up tied deck forms");
        Check(BoostUp.Discount(cards[0], cards, false, false, 1) && !BoostUp.Discount(cards[1], cards, true, false, 2) &&
            !BoostUp.Discount(cards[1], cards, false, true, 2) && !BoostUp.Discount(cards[2], cards, false, false, 2),
            "first matching form only, excluding X");
        Check(BoostUp.Torque(5, Skills.Read([2])) == 0 && BoostUp.Torque(6, Skills.Read([2])) == 15 &&
            BoostUp.Torque(6, default) == 0, "Boost Up hand threshold");
        var orchestra = Skills.Read([1, 2, 3, 5]);
        Check(Skills.Read([2]).All(Shiki) && !orchestra.All(Shiki) && !Skills.Read([3]).All(Shiki) &&
            orchestra.Orchestra([Shiki, Kozue, Kozue, Nanami]) == 95 &&
            orchestra.Orchestra(Enum.GetValues<Member>()) == 125 && Skills.Read([2]).Orchestra([]) == 65 &&
            Volley.For(Gallery.Get(Shiki), Skills.Read([4]), default).Hits == 1, "Shiki single combo, team attack bonus");
        var plan = new GardenHits(true, true, 3);
        Check(plan.Next() == 4 && plan.Next() == 1 && new GardenHits(false, false, 4).Next() == 0 &&
            new GardenHits(true, true, 0).Next() == 1, "31E and Tsukasa attack command scope");
    }

    private static void SharedUpgrades()
    {
        Check(Album.Removable(Anon, [4, 5]).SequenceEqual([5]) &&
            Album.Removable(Soyo, [0, 1, 6]).SequenceEqual([1, 6]) &&
            Album.Removable(Anon, [4], Skills.Read([5])).Length == 0,
            "prerequisites survive pending and active upgrades");
        var cost = Skills.Read([3]);
        Check(!default(Skills).CanLearn(TezukaSaki, 0, cost) &&
            !default(Skills).CanLearn(TezukaSaki, 3, cost), "reserved X and its alternative");
        int[] prior = [6, 4, 5, 1];
        var hidden = Skills.Read([5, 1]);
        var visible = Album.Visible(prior, hidden);
        Check(visible.SequenceEqual([6, 4]), "temporary downgrade leaves other upgrades active");
        var generated = SharedRules.MemoryEffects(Anon, 7, _ => 0, visible, hidden);
        int[] complete = Album.Merge(Anon, prior, generated, hidden);
        Check(complete.Take(4).SequenceEqual(prior) && complete.Length == 7 && generated.Length == 5 &&
            generated.All(i => !hidden.Has(i)), "With Me preserves upgrades and reserved slots");
        foreach (var card in Gallery.All)
        {
            int[] path = SharedRules.MemoryEffects(card.Id, 7, n => n - 1);
            foreach (var id in Album.Removable(card.Id, path))
            {
                var missing = Skills.Read([id]);
                int[] rest = Album.Visible(path, missing);
                Check(Album.Normalize(card.Id, rest).SequenceEqual(rest) &&
                    Album.Merge(card.Id, path, rest, missing).SequenceEqual(path), card.Key + " restore");
                Check(SharedRules.MemoryEffects(card.Id, 1, _ => throw new InvalidOperationException(), rest, missing)
                    .SequenceEqual(rest), card.Key + " reserved slot");
            }
        }
    }

    internal static void Run()
    {
        Support();
        SharedUpgrades();
        using var snapshot = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/steam.json")));
        var ids = snapshot.RootElement.GetProperty("cards").EnumerateArray()
            .Where(entry => entry.GetProperty("pools").EnumerateArray().Any(p => p.GetString() == "Garden"))
            .Select(row => row.GetProperty("id").GetString()).ToHashSet();
        Check(ids.Count == 56 && ids.SetEquals(Gallery.ByKey.Keys), "Steam card IDs");
        Check(Gallery.ByActor.Count == 56 && Enum.GetValues<Member>().Length == 56, "actor roster");
        var album = new Album();
        int count = 0;
        foreach (var memory in Gallery.All)
        {
            Check(Gallery.Get(memory.Id) == memory && Gallery.ByActor[memory.Actor] == memory, memory.Name);
            Check(memory.Portrait.EndsWith(".png", StringComparison.Ordinal), memory.Key);
            var order = new List<int>();
            Skills effects = default;
            while (effects.Count < memory.Limit)
            {
                var offered = effects.Offers(memory.Id, size => size - 1);
                Check(offered.Length is >= 1 and <= 3 && offered.Distinct().Count() == offered.Length &&
                    offered.All(e => effects.Allows(memory.Id, e)), memory.Name + " choice");
                order.Add(offered[0]);
                effects = Skills.Read(order);
            }
            Check(!effects.Offers(memory.Id, _ => 0).Any(), "level limit");
            album.Set(memory.Id, order);
            Check(album.Effects(memory.Id).SequenceEqual(order), "upgrade order");
            for (int i = 0; i < memory.Candidates; i++)
            {
                var one = Skills.Read([i]);
                Check(!one.Allows(memory.Id, i), "duplicate skill");
                count++;
            }
            if (memory.Type != Kind.Attack) continue;
            foreach (int mask in Enumerable.Range(0, 1 << memory.Candidates))
            {
                var test = new Measure { Alive = 1, X = 3, Die = 99, Broken = true, AnyBroken = true,
                    Single = true, First = true, Overdrive = true, Servants = 6, Belief = 10, DpRatio = .5m };
                var v = Volley.For(memory, new(mask), test);
                var target = Combatant.Enemy(1000, 100);
                Check(v.Hits > 0 && v.Strike.Preview(target) > 0 && v.Strike.BreakPower > 0, memory.Name + " attack");
            }
        }
        Check(count == 393 && new Album(album.Save()).Save() == album.Save(), "upgrade round trip");
        Check(new Album("{broken").Effects(Taki, [3]).SequenceEqual([3]), "read deck fallback");
        Check(!default(Skills).Allows(Anon, 5) && Skills.Read([4]).Allows(Anon, 5), "reflection prerequisites");
        Check(Album.Normalize(Soyo, [1, -1, 0, 1, 1, 9]).SequenceEqual([0, 1]), "Soyo order");
        Check(Album.Normalize(TezukaSaki, [3, 0, 4]).SequenceEqual([3, 4]), "X vs discount");
        Check(Album.Normalize(TezukaSaki, [0, 3]).SequenceEqual([0]), "discount vs X");
        var seen = Album.Meet("anon,taki", ["anon", "unknown", "rana"]);
        Check(seen == "anon,rana,taki" && Album.Encounters(seen).Count == 3, "story unlocks");
        var team = RosterSet.From([Taki, Taki, Anon, Tomori, Rana, Byakko]);
        Check(team.AwardLevels == 1 && team.Count(Squad.MyGo) == 4 && team.Snack && team.Bonds == 1, "duplicate bond");
        var full = RosterSet.From(Enum.GetValues<Member>());
        Stories(full);
        Check(full.AwardLevels == 2 && full.Chatter == 3 && full.Cross == 3 && full.Cavalry == 2 &&
            full.Bonds == 3 && full.Count(Squad.CryChic) == 4, "collection thresholds");
        foreach (var teamName in Enum.GetValues<Squad>().Except([Squad.MyGo, Squad.CryChic]))
            Check(full.Count(teamName) == 6, teamName.ToString());
        Check(Volley.For(Gallery.Get(Karen), Skills.Read([4, 5]), new() { Broken = true })
            is { Hits: 2, Strike.DpMultiplier: 1.5m, Strike.FinalMultiplier: 1.5m }, "Karen break");
        Check(Volley.For(Gallery.Get(Wakki), Skills.Read([6]), new() { Servants = 6 }) is { Hits: 6, Area: true }, "Wakki");
        Check(Volley.For(Gallery.Get(Ruka), Skills.Read([4]), new() { X = 0 }).Hits == 0, "zero X");
        Check(Volley.For(Gallery.Get(Yayoi), Skills.Read([3]), new() { Die = 30 }).Strike.FinalMultiplier == 0, "miss");
        Check(Volley.For(Gallery.Get(Irene), Skills.Read([6]), new() { Removed = 3 }).Strike.FinalMultiplier == 1.3m, "purge");
        var membership = Skills.Read([0, 1, 2, 3, 4, 5, 6]);
        var quote = ShopQuote.Price(100, true, false, true, 3, membership);
        Check(quote.Gold == 36 && quote.Slots == 1 && quote.Refund(50, membership) == 0 &&
            quote.Refund(51, membership) == 18 && quote.Reroll == 18, "Mari alchemy");
        Check(quote.Quality(1, 1, 30, true, membership) == 5 && quote.Quality(2, 3, 1, true, membership) == 6, "stars");
    }
}
