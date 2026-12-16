using RandomNumberGenerator = System.Security.Cryptography.RandomNumberGenerator;
using System.Text.Json;
using Godot;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Combat;
using FileAccess = Godot.FileAccess;

namespace HBRGOSakiMod.Runtime;

/// <summary>Local display-only effect. Never feed substituted text back to
/// localization tables, card IDs, room state or network messages.</summary>
public partial class GardenLanguages : Node
{
    private const string Table = "res://data/thirty_one_x_character_glossary.json";
    private readonly Dictionary<Control, (string Original, string Shown)> edited = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Control, Font?> fonts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Font, Font> variants = new(ReferenceEqualityComparer.Instance);
    private readonly int seed = RandomNumberGenerator.GetInt32(int.MaxValue);
    private LanguagePrank lexicon = null!;
    private Player owner = null!;
    private ICombatState battle = null!;
    private double elapsed;

    internal static void Begin(Player player, RosterSet team)
    {
        if (!ManualActions.Writable(player) || player.Creature.CombatState is not { } combat ||
            NCombatRoom.Instance is not { } room || room.GetNodeOrNull("GardenLanguages") != null ||
            !LanguagePrank.Active(team.Count(Squad.X31), HBRGOSakiConfig.ThirtyOneXHiddenEffectPermille,
                RandomNumberGenerator.GetInt32) || !FileAccess.FileExists(Table)) return;
        try
        {
            var words = JsonSerializer.Deserialize<LanguagePrank>(FileAccess.GetFileAsString(Table), Recollection.Json);
            if (words?.Entries is { Count: > 0 })
                room.AddChild(new GardenLanguages { Name = "GardenLanguages", battle = combat, owner = player, lexicon = words });
        }
        catch (JsonException error) { GD.PushWarning("[HBRGOSakiMod] " + error.Message); }
    }

    public override void _Process(double delta)
    {
        if (owner.Creature.CombatState != battle || CombatManager.Instance.IsOverOrEnding) { QueueFree(); return; }
        elapsed += delta;
        if (elapsed < .15) return;
        elapsed = 0;
        if (GetTree().CurrentScene is { } root) Scan(root);
    }

    private void Scan(Node node)
    {
        if (node is Control { Visible: false } or LineEdit or TextEdit || node.Name.ToString().Contains("Chat", StringComparison.OrdinalIgnoreCase)) return;
        if (node is Control surface && surface is Label or RichTextLabel or Button)
        {
            string text = surface.Get("text").AsString();
            if (!string.IsNullOrEmpty(text) && (!edited.TryGetValue(surface, out var previous) || previous.Shown != text))
            {
                string translated = lexicon.Render(text, surface.GetInstanceId(), seed);
                if (translated != text)
                {
                    edited[surface] = (text, translated);
                    ApplyFonts(surface);
                    surface.Set("text", translated);
                }
            }
        }
        foreach (Node child in node.GetChildren()) Scan(child);
    }

    private static string Slot(Control c) => c is RichTextLabel ? "normal_font" : "font";
    private void ApplyFonts(Control surface)
    {
        if (fonts.ContainsKey(surface)) return;
        string slot = Slot(surface);
        Font original = surface.GetThemeFont(slot);
        if (original == null) return;
        if (!variants.TryGetValue(original, out var variant))
        {
            var withFallback = new FontVariation { BaseFont = original };
            foreach (string name in new[] { "noto_sans", "noto_sans_devanagari" })
            {
                string path = $"res://fonts/{name}.ttf";
                if (ResourceLoader.Exists(path) && GD.Load<FontFile>(path) is { } font) withFallback.Fallbacks.Add(font);
            }
            variants.Add(original, variant = withFallback);
        }
        fonts[surface] = surface.HasThemeFontOverride(slot) ? original : null;
        surface.AddThemeFontOverride(slot, variant);
    }

    public override void _ExitTree()
    {
        foreach (var (control, pair) in edited)
            if (GodotObject.IsInstanceValid(control) && control.Get("text").AsString() == pair.Shown)
                control.Set("text", pair.Original);
        foreach (var (control, prior) in fonts)
            if (GodotObject.IsInstanceValid(control))
            {
                if (prior != null) control.AddThemeFontOverride(Slot(control), prior);
                else control.RemoveThemeFontOverride(Slot(control));
            }
        edited.Clear();
        fonts.Clear();
    }
}
