using HBRGOSakiMod.Garden;

namespace HBRGOSakiMod.Tests;

internal static class StoryEffectsChecks
{
    internal static void Run(string data,Action<string> check)
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidDataException("Story presentation: "+reason);
        }
        T Read<T>(string key) where T:class => StoryVisuals.Parse<T>(File.ReadAllText(Path.Combine(data,key+".json")));
        var catalog = Read<StoryEffects>("story_effects");
        var art = Read<StoryVisuals>("story_visuals");
        Require(catalog.Effects.Count == 52 && catalog.SchemaVersion == 1 && art.SchemaVersion == 1,"catalog");
        var frames = new HashSet<string>();
        foreach (var (key,effect) in catalog.Effects)
        {
            Require(catalog.Find(key) == effect && (effect.AliasOf == null || catalog.Find(effect.AliasOf) != null),key);
            foreach (var file in effect.Resources)
            {
                Require(SoundCue.SafeResource(file,"res://images/"),key);
                check(file);
            }
            if (effect.Kind != "sequence")
            {
                Require(effect.Kind == "filter" && effect.Filter == "invert" ||
                    effect.Kind == "recollect" && effect.Texture != null && effect.Count > 0 && effect.Lifetime > 0,key);
                continue;
            }
            var clip = effect.Frames!;
            Require(clip.Length > 0 && effect.Fps > 0 && effect.FrameAt(-1) < 0,key);
            for (int i=0;i<clip.Length;i++)
            {
                Require(effect.FrameAt((i+.25)/effect.Fps) == i,key);
                frames.Add(clip[i]);
            }
            Require(effect.FrameAt((clip.Length+.25)/effect.Fps) == (effect.Loop ? 0 : -1),key);
        }
        Require(frames.Count == 1052 && frames.Count(p => p.Contains("/story/effects/")) == 1011,"effect frames");
        foreach (var path in art.Resources) { Require(SoundCue.SafeResource(path,"res://images/"),path); check(path); }
        foreach (var font in art.Fonts.Values) check(font.Path);
        Require(art.Cutins.Count == 44 && art.MiniCutins.Count == 27,"portrait sets");
        foreach (var (key,value) in art.Cutins.Concat(art.MiniCutins))
        {
            string[] parts = key.Split('/');
            var cue = parts.Length == 2 ? new Direction("miniCutIn") { Character=parts[0], Index=int.Parse(parts[1]) }
                : new Direction("cutIn") { Character=parts[0], Outfit=parts[1], Expression=parts[2] };
            Require(art.Portrait(cue) == value,key);
        }
        Require(Direction.Operations.Distinct().Count() == 47,"command catalog");
        foreach (string op in Direction.Operations)
        {
            var command = StoryVisuals.Parse<Direction>("{\"op\":\""+op+"\",\"direction\":\"left\"}");
            Require(command.Supported && command.Seconds >= 0 && command.Slide == "left",op);
        }
        var voices = Read<Chatter>("thirty_one_a_cutin");
        Require(voices.Pick(Member.Karen,default,true,_ => 0).FirstOrDefault()?.Role == "Live","live voice");
        foreach (int roll in new[]{ 1,75,76,100 })
            Require(voices.Pick(Member.Tsukasa,default,false,_ => 0,roll).FirstOrDefault()?.Role ==
                (roll >= 76 ? "中了" : "没中"),"die reaction");
        Console.WriteLine("PASS  Story directions (47 operations, 52 effects, 1052 frames, 71 cut-ins)");
    }
}
