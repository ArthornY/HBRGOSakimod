using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Screens;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

public partial class GardenPetals : Control
{
    internal bool Sakura { get; set; }
    private float age;
    internal static ShaderMaterial? MaterialFor(string part)
    {
        string path = "res://shaders/hbr_memory_garden_" + part + ".gdshader";
        return ResourceLoader.Exists(path) && GD.Load<Shader>(path) is { } shader
            ? new ShaderMaterial { Shader = shader } : null;
    }
    public override void _Process(double delta)
    {
        age += (float)delta;
        QueueRedraw();
    }
    public override void _Draw()
    {
        for (int i=0;i<105;i++)
        {
            float x = (i*719 + age*(11+i%26))%2030 - 55;
            float y = (i*227 + age*(18+i%31))%1140 - 30;
            float phase = i*4 + age*1.6f;
            var center = new Vector2(x+Mathf.Sin(phase)*11, Sakura ? y : 1080-y);
            var color = Sakura ? new Color("ff87bdad") : new Color("fffefea8");
            float r = 1.4f+i%4;
            DrawSetTransform(center,phase,new Vector2(1,.6f+.29f*Mathf.Cos(phase)));
            DrawCircle(Vector2.Zero,r,color,true,-1,true);
        }
        DrawSetTransform(Vector2.Zero);
    }
}

[HarmonyPatch(typeof(NInspectCardScreen), "UpdateCardDisplay")]
internal static class GardenSkillIndex
{
    private static void Postfix(NInspectCardScreen __instance, NCard? ____card)
    {
        if (__instance.GetNodeOrNull<Button>("GardenSkills") is { } previous)
        {
            __instance.RemoveChild(previous);
            previous.QueueFree();
        }
        if (____card?.Model is not GardenCard model) return;
        var action = Keycap(__instance,Tr("查看升级技能","Upgrade skills"),new(0,0,268,102),() =>
        {
            var options = Enumerable.Range(0,model.Entry.Candidates).Select(index =>
                new GardenOption(index,model.SkillTitle(index),model.SkillDescription(index),Owned:model.Effects.Has(index))).ToArray();
            _ = GardenView.Pick(model.Title + Tr(" · 升级技能"," · Upgrade skills"),options,false,GardenPage.Skills);
        });
        action.Name = "GardenSkills";
        action.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        action.Position = new(__instance.Size.X/2-134,__instance.Size.Y-155);
    }
}
