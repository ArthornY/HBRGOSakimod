using System.Collections;
using System.Reflection;
using System.Text.Json;

namespace HBRGOSakiMod.Tests;

/// <summary>Compare the rebuilt managed models with the printed properties recorded from
/// the Workshop version in steam.json. No engine, combat, owner or Workshop code is loaded.</summary>
internal static class CardMetadataChecks
{
    private sealed record Card(string Id, int Cost, string Kind, string Rarity, string Target, bool X,
        int Limit, bool Block, bool Library, string[] Keywords, string[] Tags,
        bool CombatGeneration, bool ModifierGeneration,
        int? Upgraded = null, string[]? UpgradedKeywords = null, bool? UpgradedBlock = null,
        string? UpgradedTarget = null, int Options = 0, Dictionary<int, Effect>? Effects = null);

    private sealed record Effect(int? Cost = null, bool X = false, string? Add = null,
        string? Target = null, int? Except = null);

    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static object Read(object owner, string property) =>
        owner.GetType().GetProperty(property, Instance)?.GetValue(owner)
        ?? throw new InvalidDataException($"{owner.GetType().Name}.{property}");

    private static string Names(IEnumerable values) =>
        string.Join(",", values.Cast<object>().Select(v => v.ToString()).Order(StringComparer.Ordinal));

    private static IEnumerable<int[]> GardenPaths(Card row)
    {
        // Probe each available starting choice and then continue to the cap in ID order.
        // Include both mutually exclusive Tezuka paths and each of Megumi's eight choices.
        for (int first = 0; first < row.Options; first++)
        {
            if ((row.Id, first) is ("ANON_AID_HBRGO_SAKI", 5) or ("SOYO_AID_HBRGO_SAKI", 1)) continue;
            var order = new List<int> { first };
            for (int next = 0; next < row.Options && order.Count < row.Limit; next++)
            {
                if (next == first || row.Id == "SUMMER_GRASS_DREAM_HBRGO_SAKI" && next is 0 or 3 &&
                    order.Contains(3 - next)) continue;
                order.Add(next);
            }
            yield return [..order];
        }
    }

    internal static void Run(Assembly runtime, IReadOnlyDictionary<string, Type> models, JsonElement cards)
    {
        var rows = cards.Deserialize<Card[]>(new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectRequiredConstructorParameters = true
        })!;
        if (rows.Length != 407 || rows.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != rows.Length ||
            rows.Any(c => (c.Options == 0) != c.Upgraded.HasValue))
            throw new InvalidDataException("Expected 407 distinct cards, each with an upgrade cost or Garden options.");

        var cardModel = models["STRIKE_HBRGO_SAKI"].BaseType!.BaseType!;
        var mutable = cardModel.BaseType!.GetProperty("IsMutable", Instance)!;
        var upgrade = cardModel.GetMethod("UpgradeInternal", Instance, Type.EmptyTypes)!;
        var finish = cardModel.GetMethod("FinalizeUpgradeInternal", Instance, Type.EmptyTypes)!;
        var getCost = cardModel.GetProperty("EnergyCost")!.PropertyType.GetMethod("GetWithModifiers")!;
        var none = Enum.Parse(getCost.GetParameters().Single().ParameterType, "None");
        // RitsuLib assigns numeric IDs to custom single-target selectors at registration.
        var aliases = new Dictionary<object, string>();
        void Target(string owner, string field, string id)
        {
            var type = runtime.GetType("HBRGOSakiMod.Runtime." + owner, throwOnError: true)!;
            var value = type.GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            aliases.Add(value, id);
        }
        Target("HotaruAim", "Ordinary", "OwnedCannon");
        Target("HotaruAim", "Either", "OwnedCannonOrEnemy");
        Target("HotaruAim", "Maximum", "MaxLevelOwnedCannon");
        Target("PhantomAim", "Either", "OwnedPhantomOrEnemy");
        Target("SongAim", "Friendly", "FriendlyPlayerOrPhantom");

        int branches = 0, levels = 0;
        var failures = new List<string>();
        foreach (var row in rows)
        {
            var type = models[row.Id];
            string label = row.Id;
            void Check(string name, object expected, object actual)
            {
                if (!Equals(expected, actual))
                    failures.Add($"{label} {name} expected [{expected}] got [{actual}]");
            }

            void Verify(object model, int level, int[] path)
            {
                var energy = Read(model, "EnergyCost");
                int cost = level == 0 || row.Options > 0 ? row.Cost : row.Upgraded!.Value;
                var keywords = (level == 0 ? row.Keywords : row.UpgradedKeywords ?? row.Keywords).ToList();
                string target = level == 0 ? row.Target : row.UpgradedTarget ?? row.Target;
                bool x = row.X;
                foreach (int choice in path.Take(level))
                {
                    if (row.Effects?.GetValueOrDefault(choice) is not { } effect) continue;
                    cost = effect.Cost ?? cost;
                    if (effect.Add != null) keywords.Add(effect.Add);
                    if (effect.X) x = true;
                    if (effect.Target != null && (effect.Except == null || !path.Take(level).Contains(effect.Except.Value)))
                        target = effect.Target;
                }

                var aim = Read(model, "TargetType");
                Check("level", level, Read(model, "CurrentUpgradeLevel"));
                Check("type", row.Kind, Read(model, "Type").ToString()!);
                Check("rarity", row.Rarity, Read(model, "Rarity").ToString()!);
                Check("target", target, aliases.GetValueOrDefault(aim) ?? aim.ToString()!);
                // X replaces the numeric charge with zero in both native cost accessors.
                Check("canonical cost", x ? 0 : row.Cost, Read(energy, "Canonical"));
                Check("cost", x ? 0 : cost, getCost.Invoke(energy, [none])!);
                Check("X", x, Read(energy, "CostsX"));
                Check("block", level == 0 ? row.Block : row.UpgradedBlock ?? row.Block, Read(model, "GainsBlock"));
                Check("keywords", Names(keywords), Names((IEnumerable)Read(model, "Keywords")));
                Check("tags", Names(row.Tags), Names((IEnumerable)Read(model, "Tags")));
                Check("library", row.Library, Read(model, "ShouldShowInCardLibrary"));
                if (path.Length > 0)
                    Check("effect order", string.Join(",", path.Take(level)),
                        string.Join(",", ((int[])Read(model, "UpgradeEffectOrder")).Take(level)));
            }

            try
            {
                var instance = Activator.CreateInstance(type)!;
                Check("limit", row.Limit, Read(instance, "MaxUpgradeLevel"));
                Check("combat generation", row.CombatGeneration, Read(instance, "CanBeGeneratedInCombat"));
                Check("modifier generation", row.ModifierGeneration, Read(instance, "CanBeGeneratedByModifiers"));
                Verify(instance, 0, []);
                if (row.Limit == 0 || row.Limit != (int)Read(instance, "MaxUpgradeLevel")) continue;
                IEnumerable<int[]> paths = row.Options == 0 ? [Array.Empty<int>()] : GardenPaths(row);
                foreach (var path in paths)
                {
                    // ToMutable would query the game's global ModelDb. Use a new, unregistered
                    // instance per path, flip its mutability and call the normal managed upgrades.
                    var card = Activator.CreateInstance(type)!;
                    mutable.SetValue(card, true);
                    if (row.Options > 0)
                    {
                        if (path.Length != row.Limit) throw new InvalidDataException("Invalid reference order.");
                        type.GetProperty("UpgradeEffectOrder")!.SetValue(card, path.ToArray());
                        branches++;
                    }
                    for (int level = 1; level <= row.Limit; level++)
                    {
                        label = row.Id + (path.Length == 0 ? " +" + level : $" [{string.Join(",", path.Take(level))}]");
                        upgrade.Invoke(card, null);
                        finish.Invoke(card, null);
                        Verify(card, level, path);
                        levels++;
                    }
                }
            }
            catch (Exception exception)
            {
                failures.Add($"{label} failed to inspect: {exception.GetBaseException().Message}");
            }
        }
        if (failures.Count > 0)
            throw new InvalidDataException($"{failures.Count} printed card differences:\n" + string.Join("\n", failures));
        if (levels != 3079 || branches != 391)
            throw new InvalidDataException($"Expected 3079 upgrade steps and 391 Garden paths, got {levels} and {branches}.");
        Console.WriteLine($"PASS  Workshop card metadata ({rows.Length} base, {levels} upgrades, {branches} Garden paths)");
    }
}
