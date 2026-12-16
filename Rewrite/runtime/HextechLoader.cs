using System.Reflection;
using System.Resources;
using System.Runtime.Loader;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace HBRGOSakiMod.Runtime;

// The optional mod may start before or after us. Do not ask the CLR for a
// Hextech assembly by name: even type discovery stays idle until it loads.
internal static class HextechLoader
{
    private const string Adapter = "HBRGOSakiMod.HextechCompat";
    private const string External = "HextechRunes";
    private static int listening, activated;
    private static Type[] models = [];
    private static readonly Dictionary<string, string> Icons = new(StringComparer.Ordinal)
    {
        ["DoubleSwordsDoubleRune"] = "res://images/relics/doubleSwordsDoubleRune.png",
        ["ChangingSkyAspectRune"] = "res://images/relics/changingSkyAspectRune.png",
        ["AnokoRune"] = "res://images/relics/anokoRune.png",
        ["ActuallyCancerRune"] = "res://images/relics/actuallyCancerRune.png",
        ["SuperTropicalHellRune"] = "res://HextechRunes/images/relics/finalFormRune.png"
    };

    internal static void Initialize()
    {
        if (Interlocked.Exchange(ref listening, 1) != 0) return;
        var app = AppDomain.CurrentDomain;
        app.AssemblyLoad += Arrived;
        foreach (var library in app.GetAssemblies())
            if (library.GetName().Name == External) Attach(library);
    }

    private static void Arrived(object? sender, AssemblyLoadEventArgs e)
    {
        if (e.LoadedAssembly.GetName().Name == External) Attach(e.LoadedAssembly);
    }

    private static void Attach(Assembly library)
    {
        if (Interlocked.Exchange(ref activated, 1) != 0) return;
        AppDomain.CurrentDomain.AssemblyLoad -= Arrived;
        try
        {
            var api = library.GetType(External + ".HextechRunesApi", true)!;
            var methods = api.GetMethods(BindingFlags.Static | BindingFlags.Public);
            bool Supports(string name, int parameters) => methods.Any(m => m.Name == name &&
                m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 1 &&
                m.ReturnType == typeof(void) && m.GetParameters().Length == parameters);
            if (!Supports("RegisterForge", 2) || !Supports("RegisterPlayerRune", 6))
                throw new MissingMethodException("Unsupported HextechRunes API.");

            // Resolve the optional base types against the exact copy supplied
            // by the mod host, including hosts with a per-mod load context.
            var own = typeof(HextechLoader).Assembly;
            var context = AssemblyLoadContext.GetLoadContext(library) ?? AssemblyLoadContext.Default;
            using var stream = own.GetManifestResourceStream(Adapter + ".dll") ??
                throw new MissingManifestResourceException(Adapter);
            var plugin = context.LoadFromStream(stream);
            var register = plugin.GetType(Adapter + ".HextechCompatEntry", true)!
                .GetMethod("RegisterAll", [typeof(Type)])!.CreateDelegate<Action<Type>>();
            var concrete = plugin.GetExportedTypes()
                .Where(t => !t.IsAbstract && typeof(RelicModel).IsAssignableFrom(t)).ToArray();
            if (concrete.Length != 9) throw new TypeLoadException("Incomplete 31O Hextech models.");
            var harmony = new Harmony(Adapter);
            var getter = AccessTools.PropertyGetter(typeof(ReflectionHelper), "ModTypes");
            harmony.Patch(getter, postfix: new HarmonyMethod(typeof(HextechLoader), nameof(Expose)));
            Volatile.Write(ref models, concrete);
            register(typeof(HextechEffects));
            HookIcon(library, harmony, "HextechAssets", "TryGetCustomRelicIconPath",
                typeof(RelicModel), typeof(string), nameof(ResolveIcon));
            HookIcon(library, harmony, "HextechAssetHooks", "LoadPortableTexture",
                typeof(string), typeof(Texture2D), nameof(ReadTexture));
        }
        catch (Exception error)
        {
            GD.PushWarning($"[HBRGOSakiMod] Hextech compatibility failed: {error.GetBaseException().Message}");
        }
    }

    private static void HookIcon(Assembly library, Harmony harmony, string owner, string name,
        Type argument, Type result, string patch)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var target = library.GetType(External + "." + owner)?.GetMethod(name, flags, null, [argument], null);
        if (target?.ReturnType == result)
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(HextechLoader), patch));
    }

    private static void Expose(ref Type[] __result)
    {
        var extra = Volatile.Read(ref models);
        if (extra.Length != 0) __result = __result.Union(extra).ToArray();
    }

    private static bool ResolveIcon(RelicModel? __0, ref string __result)
    {
        if (__0 == null || !Volatile.Read(ref models).Contains(__0.GetType()) ||
            !Icons.TryGetValue(__0.GetType().Name, out string? icon)) return true;
        __result = icon;
        return false;
    }

    private static bool ReadTexture(string? __0, ref Texture2D __result)
    {
        if (__0 == null || !__0.StartsWith("res://images/relics/", StringComparison.Ordinal) ||
            !Icons.ContainsValue(__0) || !ResourceLoader.Exists(__0)) return true;
        var texture = ResourceLoader.Load<Texture2D>(__0);
        if (!GodotObject.IsInstanceValid(texture) || texture.GetWidth() < 1 || texture.GetHeight() < 1) return true;
        __result = texture;
        return false;
    }

    private static IEnumerable<RelicModel> Owned(Creature? creature, string name)
    {
        if (creature?.Player is not { } player) yield break;
        var model = Volatile.Read(ref models).FirstOrDefault(t => t.Name == name);
        if (model != null)
            foreach (var relic in player.Relics)
                if (relic.GetType() == model) yield return relic;
    }

    internal static bool HasDoubleSwordsDoubleRune(Creature? creature) =>
        Owned(creature, "DoubleSwordsDoubleRune").Any();
    internal static bool HasChangingSkyAspectRune(Creature? creature) =>
        Owned(creature, "ChangingSkyAspectRune").Any();
    internal static int GetSwordheartMaximumBonus(Creature? creature) =>
        Owned(creature, "SwordheartForge").Sum(relic =>
            relic.GetType().GetProperty("SwordheartMaximumBonus")?.GetValue(relic) is int count ? Math.Max(0, count) : 0);
}
