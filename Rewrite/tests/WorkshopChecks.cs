using System.Security.Cryptography;
using System.Text.Json;

namespace HBRGOSakiMod.Tests;

/// <summary>Optional offline fixture check. Do not load or execute the supplied assembly.</summary>
internal static class WorkshopChecks
{
    internal static void Run(string directory)
    {
        using var data = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/steam.json")));
        var source = data.RootElement;
        foreach (string ext in new[] { "json", "dll", "pdb", "pck" })
        {
            var name = "HBRGOSakiMod." + ext;
            using var stream = File.OpenRead(Path.Combine(directory, name));
            var actual = Convert.ToHexStringLower(SHA256.HashData(stream));
            if (actual != source.GetProperty("sha256").GetProperty(name).GetString())
                throw new InvalidDataException($"{name} differs from the reference. Keep the current baseline intact.");
        }
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "HBRGOSakiMod.json")));
        var info = manifest.RootElement;
        var ids = info.GetProperty("dependencies").EnumerateArray().Select(d => d.GetProperty("id").GetString()).ToHashSet();
        if (info.GetProperty("id").GetString() != "HBRGOSakiMod" ||
            source.GetProperty("version").GetString() != info.GetProperty("version").GetString() ||
            !ids.IsSupersetOf(["BaseLib", "STS2-RitsuLib"]))
            throw new InvalidDataException("Unexpected Workshop version or dependencies.");
        Console.WriteLine($"PASS  Workshop {source.GetProperty("version")} / {source.GetProperty("manifest")} (4 files)");
    }
}
