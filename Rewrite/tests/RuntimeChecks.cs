using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Story;

namespace HBRGOSakiMod.Tests;

/// <summary>Check the locally built adapter with its compile-time references.
/// This never invokes the mod initializer, creates a game, or loads the Workshop DLL.</summary>
internal static class RuntimeChecks
{
    public static void Run(string references, bool apiOnly = false)
    {
        var build = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../runtime/.godot/mono/temp/bin/Release/HBRGOSakiMod.dll"));
        string refs = Path.GetFullPath(references);
        Assembly? Resolve(AssemblyLoadContext context, AssemblyName name)
        {
            var candidate = Path.Combine(refs, name.Name + ".dll");
            return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
        }
        var loader = AssemblyLoadContext.Default;
        loader.Resolving += Resolve;
        try
        {
            var runtime = loader.LoadFromAssemblyPath(build);
            HextechChecks.Run(runtime, apiOnly);
            SceneChecks.ValidateHost(runtime);
            WorkshopHudChecks.ValidateHost(runtime);
            PatchChecks.ValidateHost(runtime);
            DriveChecks.ValidateHost(runtime);
            PaymentChecks.ValidateHost(runtime);
            if (!apiOnly) CheckModels(runtime);
        }
        finally { loader.Resolving -= Resolve; }
    }

    private static void CheckModels(Assembly runtime)
    {
        Type Model(string name) => runtime.GetType("HBRGOSakiMod.Runtime." + name, throwOnError: true)!;
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
        ChapterChecks.ValidateHost(runtime);
        HotaruChecks.ValidateHost(runtime);
        GardenChecks.ValidateHost(runtime);
        Model("WorldContent").GetMethod("Validate", hidden)!.Invoke(null, null);
        ManualChecks.ValidateHost(runtime);
        RewardChecks.ValidateHost(runtime);
        PreviewChecks.ValidateHost(runtime);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(Model("RewardCloudsOption").TypeHandle);
        var registry = Model("Registration");
        registry.GetMethod("Validate", hidden)!.Invoke(null, null);
        var entry = registry.CustomAttributes.Single(a => a.AttributeType.Name == "ModInitializerAttribute");
        if (registry.GetMethod((string)entry.ConstructorArguments[0].Value!) is not { IsStatic: true })
            throw new InvalidDataException("Missing mod initializer.");
        var models = runtime.GetExportedTypes().Select(type => (type, key: type.CustomAttributes
            .SingleOrDefault(a => a.AttributeType.Name == "CustomIDAttribute")?.ConstructorArguments[0].Value as string))
            .Where(m => m.key != null).ToDictionary(m => m.key!, m => m.type, StringComparer.Ordinal);
        using var contract = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/steam.json")));
        string[] choices = ["REPTURE_BOW_CHOICE_HBRGO_SAKI", "REPTURE_DUAL_SWORDS_CHOICE_HBRGO_SAKI"];
        var cards = Deck.ByKey.Keys.Concat(choices).ToHashSet();
        string[] additionalRelics = ["KETSU", "GUIDE_LITTLE_HAND", "FEINT_LIKE_WIND", "FLEETING_CLOUDS",
            "SHIELD_LOCK", "METRONOME_THIRTY_ONE_O", "MARK_OF_SEVEN", "BONE_CHINA_TEACUP", "SAKURA_SWORD_TASSEL",
            "SCORE_OF_HARUHIKAGE", "MUSIC_STAND"];
        string[] bonusCards = ["RECALL_HBRGO_SAKI", "AMNESIA_HBRGO_SAKI"];
        var steamRelics = contract.RootElement.GetProperty("RewardRelicTypes").EnumerateArray()
            .Select(r => r.GetString()!).ToArray();
        var selected = Roster.ThirtyOneO.Relics.Concat(additionalRelics).Append("RESTORATION_MOMENT").ToHashSet();
        var relicOrder = (IEnumerable<Type>)Model("RewardCatalog").GetProperty("Relics", hidden)!.GetValue(null)!;
        var orderedIds = steamRelics.Where(selected.Contains).ToArray();
        var actualIds = relicOrder.Select(type => models.Single(p => p.Value == type).Key).ToArray();
        if (!orderedIds.SequenceEqual(actualIds))
            throw new InvalidDataException($"Workshop order [{string.Join(", ", orderedIds)}] " +
                $"registered [{string.Join(", ", actualIds)}]");
        cards.UnionWith(bonusCards);
        var knownCards = contract.RootElement.GetProperty("cards").EnumerateArray()
            .Select(c => c.GetProperty("id").GetString()!).ToHashSet();
        if (!knownCards.IsSupersetOf(cards)) throw new InvalidDataException("Unknown card registration.");
        IEnumerable<string> Text(string key) => contract.RootElement.GetProperty(key).EnumerateArray().Select(p => p.GetString()!);
        void Match(string category, IEnumerable<string> keys)
        {
            static bool Derived(Type? type, string category) => type != null &&
                (type.Name == category || Derived(type.BaseType, category));
            var actual = models.Where(m => Derived(m.Value, category)).Select(m => m.Key).ToHashSet();
            var expected = keys.ToHashSet();
            if (!actual.SetEquals(expected))
                throw new InvalidDataException($"{category} missing [{string.Join(", ", expected.Except(actual))}] " +
                    $"unexpected [{string.Join(", ", actual.Except(expected))}]");
        }
        Match("CardModel", knownCards);
        CardMetadataChecks.Run(runtime, models, contract.RootElement.GetProperty("cards"));
        Match("RelicModel", steamRelics.Concat(Text("InternalRelicTypes")));
        Match("PotionModel", Text("PotionTypes"));
        Match("EventModel", StoryBook.Names
            .Select(name => StoryBook.Prefix + name).Append("CHIHAYA_ANON_TOGAWA_SAKIKO"));
        StoryChecks.Registration(Model("StoryEvent"), models);
        Match("ActModel", ["HBRGO_ACT_FOUR"]);
        Match("CharacterModel", Roster.All.Select(hero => hero.Id));
        Match("EncounterModel", Text("encountersTextKeys").Where(key => key != "HBRGO_ACT_ONE_SET"));
        Match("MonsterModel", Text("monstersTextKeys").Where(key => !key.StartsWith("HBRGO_SAKI_MOD_MONSTER_HOTARU_")));
        foreach (var key in new[] { "FRAGILE_POWER", "AMNESIA_DRAW_REDUCTION_POWER", "SHIELD_LOCK_POWER" })
            if (!models.ContainsKey(key)) throw new InvalidDataException(key);
        foreach (var (key, type) in models)
            if (type.GetConstructor(Type.EmptyTypes) == null) throw new InvalidDataException("Missing default constructor " + key);
        var pool = registry.GetMethod("RelicPoolFor", hidden)!.CreateDelegate<Func<Type, Type>>();
        foreach (string key in selected)
        {
            var expectedPool = Model(additionalRelics.Skip(5).Contains(key)
                ? "HBRGOSaki31ORelicPool" : "HBRGOSakiRelicPool");
            if (pool(models[key]) != expectedPool) throw new InvalidDataException("Wrong relic pool for " + key);
        }
        var allow = Model("HBRGOSakiCardPool").GetMethod("CanUnlock", hidden)!;
        var excluded = cards.Where(id => !(bool)allow.Invoke(null, [id])!).ToHashSet();
        Card[] exceptions = [Card.ChihayaClassmate, Card.Anoko, Card.MagicSwordLuckySeven, Card.MagicSwordMode, Card.Feint];
        if (!excluded.SetEquals(choices.Concat(bonusCards).Concat(exceptions.Select(id => Deck.Definitions[id].Key))))
            throw new InvalidDataException("31O reward card filter mismatch.");
        var strength = Model("FragilePower").GetMethod("Strength")!.CreateDelegate<Func<int, decimal>>();
        if (strength(0) != 0 || strength(1) != 30 || strength(2) != 37.5m || strength(3) != 46.875m)
            throw new InvalidDataException("Unexpected fragile power scaling.");
        Console.WriteLine($"PASS  Runtime contracts ({models.Count} model IDs, {excluded.Count} exclusions, fragile)");
    }
}
