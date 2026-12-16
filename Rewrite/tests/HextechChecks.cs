using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;

namespace HBRGOSakiMod.Tests;

internal static class HextechChecks
{
    public static void Run(Assembly runtime, bool apiOnly)
    {
        const string name = "HBRGOSakiMod.HextechCompat";
        if (runtime.GetReferencedAssemblies().Any(a => a.Name is name or "HextechRunes"))
            throw new InvalidDataException("The optional adapter has become a direct runtime dependency.");
        using var stream = runtime.GetManifestResourceStream(name + ".dll")
            ?? throw new InvalidDataException("Missing embedded adapter.");
        using (var pe = new PEReader(stream, PEStreamOptions.LeaveOpen))
        {
            var metadata = pe.GetMetadataReader();
            string[] expected = ["SwordheartForge", "ChargeForge", "SixSenseForge", "DpForge",
                "DoubleSwordsDoubleRune", "ChangingSkyAspectRune", "AnokoRune", "SuperTropicalHellRune", "ActuallyCancerRune"];
            var types = metadata.TypeDefinitions.Select(t => metadata.GetString(metadata.GetTypeDefinition(t).Name));
            if (expected.Except(types).Any()) throw new InvalidDataException("Missing Hextech model.");
        }

        // Bind the main mod delegates without instantiating any relics, calling the
        // third-party API, registering a mod or running its initializer.
        stream.Position = 0;
        var plugin = AssemblyLoadContext.GetLoadContext(runtime)!.LoadFromStream(stream);
        var bridge = plugin.GetType(name + ".MainModBridge", true)!;
        var source = runtime.GetType("HBRGOSakiMod.Runtime.HextechEffects", true)!;
        var fields = bridge.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (fields.Length != 12) throw new InvalidDataException("Incomplete Hextech bridge.");
        foreach (var field in fields)
        {
            var invoke = field.FieldType.GetMethod("Invoke")!;
            var method = source.GetMethod(field.Name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (method == null || method.ReturnType != invoke.ReturnType ||
                !invoke.GetParameters().Select(p => p.ParameterType).SequenceEqual(method.GetParameters().Select(p => p.ParameterType)))
                throw new InvalidDataException("Mismatched Hextech delegate " + field.Name);
        }
        // The beta host module initializer depends on engine startup. The
        // interface-only pass must not invoke constructors or delegates.
        if (!apiOnly)
        {
            var instance = Activator.CreateInstance(bridge, [source]);
            if (fields.Any(f => f.GetValue(instance) is not Delegate))
                throw new InvalidDataException("Missing Hextech binding.");
        }
        var mode = apiOnly ? "signatures" : "bindings";
        Console.WriteLine($"PASS  Embedded Hextech bridge (4 forges, 5 runes, 12 {mode})");
    }
}
