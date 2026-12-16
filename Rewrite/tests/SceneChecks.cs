using System.Reflection;
using System.Text.Json;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Shared;

namespace HBRGOSakiMod.Tests;

internal static class SceneChecks
{
    // Direct external script references read from the Workshop packed scenes.
    private static Dictionary<string, string[]> References => JsonSerializer.Deserialize<Dictionary<string, string[]>>(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/scene-refs.json")))!;

    public static void CheckResources(Action<string> check)
    {
        CombatVisualChecks.Assets(check);
        foreach (var (script, scenes) in References)
        {
            check(script);
            foreach (string scene in scenes) check(scene);
        }
        foreach (var look in Enum.GetValues<CombatLook>()) check(CombatPortrait.Image(look));
    }

    public static void ValidateHost(Assembly runtime)
    {
        var scripts = runtime.GetTypes().SelectMany(t => t.CustomAttributes
            .Where(a => a.AttributeType.Name == "ScriptPathAttribute")
            .Select(a => (path: (string)a.ConstructorArguments[0].Value!, type: t)))
            .ToDictionary(pair => pair.path, pair => pair.type, StringComparer.Ordinal);
        var expected = References;
        if (expected.Count != 14) throw new InvalidDataException("Incomplete scene dependency list");
        foreach (string key in expected.Keys)
        {
            if (!scripts.TryGetValue("res://" + key, out var script) || script.Name != Path.GetFileNameWithoutExtension(key))
                throw new InvalidDataException($"Scene cannot resolve {key}");
            string contract = script.Name switch
            {
                "NHBRGOSakiParticlesContainer" => "NParticlesContainer",
                "NHBRGOSakiMegaLabel" => "MegaLabel",
                "NHBRGOSakiEnergyCounter" => "NEnergyCounter",
                "NHBRGOSakiCardTrailVfx" => "NCardTrailVfx",
                "NLibraryEvent" => "ICustomEventNode",
                _ when script.Name.EndsWith("RestSiteCharacter") => "NRestSiteCharacter",
                _ => "NCreatureVisuals"
            };
            var current = script.BaseType;
            while (current != null && current.Name != contract) current = current.BaseType;
            if (current == null && !script.GetInterfaces().Any(i => i.Name == contract))
                throw new InvalidDataException($"{key} requires {contract}");
        }
        Console.WriteLine($"PASS  {expected.Count} scene script bindings for {expected.Values.SelectMany(s => s).Distinct().Count()} scenes");
    }

    public static void Run()
    {
        CombatVisualChecks.Run();
        var stance = new Stance(Form.Normal, NextChases: true);
        stance = SharedRules.ChangeMode(stance, Requirement.None, Requirement.Scythe);
        if (stance.NextChases || stance.Switches != 1 ||
            SharedRules.ChangeMode(stance, Requirement.Scythe, Requirement.Scythe) != stance ||
            SharedRules.ChangeMode(stance, Requirement.Scythe, Requirement.Bow) is not { Current: Form.Bow, Switches: 2 })
            throw new InvalidOperationException("Mode transition counted incorrectly");
        if (CombatPortrait.Choose(Requirement.Scythe, false, true, true, false) != CombatLook.Scythe ||
            CombatPortrait.Choose(Requirement.Dual, false, true, false, false) != CombatLook.Magic ||
            CombatPortrait.Choose(Requirement.Bow, true, true, true, false) != CombatLook.ThirtyA ||
            CombatPortrait.Choose(Requirement.None, true, false, false, true) != CombatLook.Narby)
            throw new InvalidOperationException("Portrait override order");
        // The packed 31O scene centers its normal sprite at (15, -131) with scale .17.
        var normal = CombatPortrait.Place(CombatLook.Normal, 3072, 5504, .17f, 15);
        float lowerEdge = -131 + 5504 * .17f * normal.Zoom / 2;
        if (normal.X != 15 || Math.Abs(lowerEdge - 13.5f) > .001f)
            throw new InvalidOperationException("31O normal portrait must fit the original combat bounds");
        var left = CombatPortrait.Place(CombatLook.Twin, 800, 941, .17f, 15);
        var right = CombatPortrait.Place(CombatLook.Twin, 800, 941, -.17f, 15);
        if (Math.Abs(left.Zoom - 1.6f) > .00001f || left.X >= 0 || left.X != -right.X ||
            CombatPortrait.Place(CombatLook.Narby, 512, 500, .2f, 15) != (1, 15))
            throw new InvalidOperationException("Combat portrait scale and facing");
    }
}
