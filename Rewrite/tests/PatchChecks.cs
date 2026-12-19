using System.Reflection;
using System.Reflection.Emit;

namespace HBRGOSakiMod.Tests;

/// <summary>Harmony binds parameters by name. Catch a renamed parameter, a
/// missing overload or an incompatible return slot without patching the game.</summary>
internal static class PatchChecks
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Static | BindingFlags.Instance;

    private static CustomAttributeData? Target(MemberInfo member) => member.CustomAttributes
        .SingleOrDefault(a => a.AttributeType.Name == "HarmonyPatch" && a.ConstructorArguments.Count >= 2);

    // Verify the call sites used by the turn adapters without applying patches
    // or invoking host code. A valid method signature alone cannot detect a
    // changed membership test or a second ready-signal publisher.
    private static readonly Dictionary<short, OpCode> Instructions = typeof(OpCodes)
        .GetFields(BindingFlags.Static | BindingFlags.Public).Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(op => op.Value);

    private static IEnumerable<MethodInfo> Calls(MethodBase source)
    {
        var il = source.GetMethodBody()?.GetILAsByteArray() ?? throw new InvalidDataException(source.Name);
        for (int i = 0; i < il.Length;)
        {
            short code = il[i++];
            if (code == 0xfe) code = unchecked((short)(0xfe00 | il[i++]));
            var op = Instructions[code];
            if ((op == OpCodes.Call || op == OpCodes.Callvirt) &&
                source.Module.ResolveMethod(BitConverter.ToInt32(il, i)) is MethodInfo call)
            {
                yield return call;
            }
            i += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineI or OperandType.ShortInlineVar or OperandType.ShortInlineBrTarget => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => checked(4 + 4 * BitConverter.ToInt32(il, i)),
                _ => 4
            };
        }
    }

    private static void CheckTurnCall(MethodInfo source, bool signal)
    {
        int found = Calls(source).Count(call => signal
            ? call.Name == "TrySetResult" && call.DeclaringType is { IsGenericType: true } channel &&
                channel.GetGenericTypeDefinition() == typeof(TaskCompletionSource<>) &&
                channel.GenericTypeArguments.Single().Name == "EndTurnSignal"
            : call.DeclaringType == typeof(Enumerable) && call.Name == "Contains" &&
                call.GetParameters().Length == 2 && call.GetGenericArguments().SingleOrDefault()?.Name == "Player");
        if (found != 1) throw new InvalidDataException($"{source.Name} expected one turn call, found {found}.");
    }

    private static void CheckMapAndHud(Assembly runtime)
    {
        var boot = runtime.GetType("HBRGOSakiMod.Runtime.Registration", true)!.GetMethod("Install", All)!;
        var calls = Calls(boot).ToList();
        int scripts = calls.FindIndex(m => m.DeclaringType?.Name == "RitsuLibFramework" &&
            m.Name == "EnsureGodotScriptsRegistered");
        int patch = calls.FindIndex(m => m.DeclaringType?.Name == "Harmony" && m.Name == "PatchAll");
        int pointer = calls.FindIndex(m => m.DeclaringType?.Name == "CursorEffects" && m.Name == "EnsureInstalled");
        if (scripts < 0 || patch <= scripts || pointer <= patch ||
            !runtime.CustomAttributes.Any(a => a.AttributeType.Name == "AssemblyHasScriptsAttribute"))
            throw new InvalidDataException("Scene registration or existing cursor setup missing from mod startup.");
        Console.WriteLine("PASS  Godot scene registration and late cursor installation");
        var game = runtime.GetType("HBRGOSakiMod.Runtime.SoulOfAnchor", true)!.BaseType!.BaseType!.Assembly;
        Type Native(string name) => game.GetType("MegaCrit.Sts2.Core." + name, true)!;
        var gauge = runtime.GetType("HBRGOSakiMod.Runtime.GaugeSurface", true)!;
        var refresh = Native("Nodes.Combat.NHealthBar").GetMethod("RefreshValues", All)!;
        if (!Equals(Target(gauge)?.ConstructorArguments[1].Value, refresh.Name) ||
            !Calls(refresh).Any(m => m.Name == "RefreshForeground") ||
            !Calls(gauge.GetMethod("RefreshColors", All)!).Any(m => m.Name == "set_SelfModulate"))
            throw new InvalidDataException("HP texture must clear the host tint after the native refresh.");
        Console.WriteLine("PASS  HP tint reset after native foreground refresh");
        var story = runtime.GetType("HBRGOSakiMod.Runtime.StoryStage", true)!;
        var words = Calls(story.GetMethod("Words", All)!).Select(m => m.Name).ToList();
        int box = words.IndexOf("Layer"), wrap = words.IndexOf("set_AutowrapMode");
        if (box < 0 || wrap <= box || words.IndexOf("set_Text") <= wrap ||
            !words.Contains("set_ClipText") || !words.Contains("set_MaxLinesVisible"))
            throw new InvalidDataException("Story text must wrap inside an already sized label.");
        var odds = Native("Odds.UnknownMapPointOdds");
        var expected = typeof(IReadOnlyDictionary<,>).MakeGenericType(Native("Rooms.RoomType"), typeof(float));
        foreach (string field in new[] { "_baseOdds", "_nonEventOdds" })
            if (odds.GetField(field, All)?.FieldType is not { } type || !expected.IsAssignableFrom(type))
                throw new InvalidDataException("Incompatible unknown room odds " + field);
        var path = Native("Map.GoldenPathActMap").GetConstructor(All, null, [Native("Runs.IRunState")], null)
            ?? throw new InvalidDataException("Missing Golden Path constructor");
        if (Calls(path).Count(m => m.DeclaringType == typeof(Enumerable) && m.Name == "ToList" &&
                m.GetGenericArguments().SingleOrDefault()?.Name == "MapPointType") != 1)
            throw new InvalidDataException("Golden Path has changed its route construction");
        var menu = Native("Nodes.Combat.NTargetManager");
        if (menu.GetField("_validTargetsType", All)?.FieldType.Name != "TargetType" ||
            !Calls(menu.GetMethod("_Process", All)!).Any(m => m.Name == "get_IsHittable") ||
            Native("Nodes.Combat.NEnergyCounter").GetField("_player", All)?.FieldType.Name != "Player")
            throw new InvalidDataException("Target selection or energy UI binding has changed");
        Console.WriteLine("PASS  Scouting odds, Golden Path, cannon targeting and energy UI");
    }

    public static void ValidateHost(Assembly runtime)
    {
        CheckMapAndHud(runtime);
        var discovery = runtime.GetType("HBRGOSakiMod.Runtime.CardPoolDiscovery", true)!;
        var target = Target(discovery)!.ConstructorArguments;
        if (((Type)target[0].Value!).FullName != "MegaCrit.Sts2.Core.Models.ModelDb" ||
            !Equals(target[1].Value, "AllCardPools") ||
            !Calls(discovery.GetMethod("Postfix", All)!).Any(m => m.Name == "GetId" &&
                m.GetGenericArguments().SingleOrDefault()?.Name == "HBRGOSakiCardPool"))
            throw new InvalidDataException("Missing common card pool in native card discovery.");
        AssetChecks.CheckFormText();
        Console.WriteLine("PASS  Common pool discovery and localized form choices");
        var methods = new HashSet<MethodInfo>();
        foreach (var type in runtime.GetTypes().Where(t => t.Namespace == "HBRGOSakiMod.Runtime"))
        {
            var group = Target(type);
            foreach (var patch in type.GetMethods(All | BindingFlags.DeclaredOnly))
            {
                if (!patch.IsStatic) continue;
                var attr = Target(patch);
                if (attr == null && (group == null || patch.Name is not ("Prefix" or "Postfix" or "Finalizer")))
                    continue;
                var args = (attr ?? group)!.ConstructorArguments;
                var owner = (Type)args[0].Value!;
                var name = (string)args[1].Value!;
                Type[]? overload = null;
                foreach (var extra in args.Skip(2))
                {
                    if (extra.ArgumentType == typeof(Type[]))
                        overload = ((IEnumerable<CustomAttributeTypedArgument>)extra.Value!).Select(a => (Type)a.Value!).ToArray();
                    else if (extra.ArgumentType.Name == "MethodType")
                        name = Enum.GetName(extra.ArgumentType, extra.Value!) switch
                        {
                            "Getter" => "get_" + name,
                            "Setter" => "set_" + name,
                            "Normal" => name,
                            _ => throw new NotSupportedException($"{owner.Name}.{name} patch target")
                        };
                    else throw new NotSupportedException(extra.ArgumentType.Name);
                }
                var candidates = owner.GetMethods(All).Where(m => m.Name == name && !m.IsGenericMethod &&
                    (overload == null || m.GetParameters().Select(p => p.ParameterType).SequenceEqual(overload))).ToArray();
                if (candidates.Length > 1) throw new InvalidDataException($"Ambiguous patch {type.Name}: {owner.FullName}.{name}");
                var source = candidates.SingleOrDefault() ??
                    throw new MissingMethodException(owner.FullName, name);
                methods.Add(source);
                if (patch.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyTranspiler") &&
                    type.Name is "TurnSignal" or "PersonalParticipation")
                    CheckTurnCall(source, type.Name == "TurnSignal");
                var parameters = source.GetParameters();
                // A prefix may forward dryRun to its postfix through Harmony's __state.
                // Every shield patch must distinguish previews from the actual hit.
                if (name == "DamageBlockInternal" && parameters.Any(p => p.Name == "dryRun") &&
                    !type.GetMethods(All | BindingFlags.DeclaredOnly)
                        .Where(m => m.Name is "Prefix" or "Postfix")
                        .SelectMany(m => m.GetParameters()).Any(p => p.Name == "dryRun" && p.ParameterType == typeof(bool)))
                    throw new InvalidDataException($"{type.Name} ignores damage previews.");
                foreach (var input in patch.GetParameters())
                {
                    string p = input.Name!;
                    if (p == "__state" || (p == "instructions" &&
                        patch.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyTranspiler"))) continue;
                    Type? expected = p switch
                    {
                        "__instance" when !source.IsStatic => owner,
                        "__result" => source.ReturnType,
                        _ when p.StartsWith("___") => owner.GetField(p[3..], All)?.FieldType,
                        _ when p.StartsWith("__") && int.TryParse(p[2..], out int index)
                            => parameters[index].ParameterType,
                        _ => parameters.SingleOrDefault(q => q.Name == p)?.ParameterType
                    };
                    var field = input.ParameterType;
                    if (field.IsByRef) field = field.GetElementType()!;
                    if (expected?.IsByRef == true) expected = expected.GetElementType();
                    if (expected == null || !field.IsAssignableFrom(expected))
                        throw new InvalidDataException($"{owner.Name}.{name} parameter {p} expected {field}, found {expected}");
                }
            }
        }
        if (methods.Count == 0) throw new InvalidDataException("No patch declarations found.");
        Console.WriteLine($"PASS  {methods.Count} native method signatures for Harmony");
    }
}
