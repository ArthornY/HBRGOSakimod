using Godot;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Localization;
using static HBRGOSakiMod.Runtime.ManualArt;

namespace HBRGOSakiMod.Runtime;

public partial class ManualOverlay
{
    private static readonly string[] SenseNotes =
    [
        "黑祥侧，分离时 +3（原作称其本身不染色）","黑祥侧，分离时 +5（原作称其本身不染色）",
        "白祥侧，分离时 +3","灰，越高越不愿依赖他人","白祥侧，分离时 +3","黑祥侧，分离时 +3（源自世界观的“污染”）"
    ];
    private Sense selectedSense;
    private int repeating;
    private double held, nextStep;
    private static Vector2 Axis(int id) => Vector2.Up.Rotated(id * Mathf.Tau / 6);

    private void DrawRadar(Control parent, Vector2 center, float radius, bool mini)
    {
        var chart = Layer(parent,0,0,parent.Size.X,parent.Size.Y);
        Vector2 Point(int id,int level) => center + Axis(id) * radius * Math.Clamp(level,0,99)/99;
        Vector2[] RingAt(int level) => Enumerable.Range(0,7).Select(i => Point(i%6,level)).ToArray();
        int[] ticks = mini ? [50,99] : [20,40,60,80,99];
        chart.Draw += () =>
        {
            float disk = mini ? 124 : 250;
            foreach (int sign in new[] { -1,1 })
            {
                var arc = Enumerable.Range(0,49).Select(i =>
                    center + Vector2.Right.Rotated(i * Mathf.Pi/48*sign)*disk).ToArray();
                chart.DrawColoredPolygon(arc,new Color(sign > 0 ? "eef1fb21" : "1a071299"));
            }
            chart.DrawDashedLine(center-Vector2.Right*disk,center+Vector2.Right*disk,new("c9cbe058"),1,4,true,true);
            foreach (int tick in ticks)
            {
                chart.DrawPolyline(RingAt(tick),new Color(Aqua,tick == 99 ? .55f : .22f),tick == 99 ? 2 : 1,true);
                if (!mini) chart.DrawString(Face,Point(0,tick) + new Vector2(6,18),tick.ToString(),
                    HorizontalAlignment.Left,-1,16,Quiet);
            }
            var threshold = RingAt(30);
            for (int i = 0; i < 6; i++)
            {
                chart.DrawDashedLine(threshold[i],threshold[i+1],new Color(Ice,.7f),mini ? 1.5f : 2,mini ? 4 : 6,true,true);
                chart.DrawLine(center,Point(i,99),new Color(Aqua,.3f),1,true);
            }
            void Polygon(bool preview)
            {
                var points = SenseRun.Order.Select(id => Point((int)id,manual.Senses.Levels[id] +
                    (preview ? draft.Delta[id] : 0))).ToArray();
                var color = preview ? Pink : Ice;
                for (int i = 0; i < points.Length; i++)
                {
                    var a = points[i];
                    var b = points[(i+1)%6];
                    if (Mathf.Abs((a-center).Cross(b-center)) > .01f)
                        chart.DrawColoredPolygon([center,a,b],new Color(color,preview ? .22f : .28f));
                }
                chart.DrawPolyline([..points,points[0]],color,preview ? 2 : mini ? 2.5f : 3,true);
            }
            if (draft.Delta.Sum > 0) Polygon(true);
            Polygon(false);
            if (!mini)
                foreach (var id in SenseRun.Order)
                    chart.DrawCircle(Point((int)id,manual.Senses.Levels[id]+draft.Delta[id]),
                        selectedSense == id ? 8 : 5,draft.Delta[id] > 0 ? Pink : Colors.White);
        };
    }

    private void HoldPoint(double delta)
    {
        if (repeating == 0) return;
        if (!CanEdit || page != ManualPage.Senses || !Input.IsMouseButtonPressed(MouseButton.Left))
        {
            repeating = 0;
            return;
        }
        held += Math.Min(.25,delta);
        var old = draft;
        while (held >= nextStep)
        {
            draft = draft.Adjust(manual.Senses,selectedSense,repeating);
            nextStep += Math.Max(.025,.18*Math.Exp(-.8*(nextStep-.4)));
        }
        if (draft != old) Render();
    }

    private void PointButton(Control root,Sense id,bool plus,bool disabled)
    {
        int direction = plus ? 1 : -1;
        string key = plus ? "btnPlus" : "minus";
        var node = Target(root,(plus ? "Plus" : "Minus")+id,plus ? 156 : 0,15,44,44,() =>
        {
            selectedSense = id;
            repeating = Input.IsMouseButtonPressed(MouseButton.Left) ? direction : 0;
            held = 0;
            nextStep = .4;
            draft = draft.Adjust(manual.Senses,id,direction);
            notice = "";
            Render();
        },disabled,22);
        node.ActionMode = BaseButton.ActionModeEnum.Press;
        node.TooltipText = (plus ? "增加" : "撤回")+Names[(int)id];
        var image = Art(node,key+(disabled ? "Disable" : "Normal"),0,0,44,44);
        Highlight(node,on => image.Texture = Load(key + (on ? "Active" : "Normal")));
    }

    private void DrawSenses()
    {
        var center = new Vector2(418,328);
        DrawRadar(surface,center,236,false);
        var senses = manual.Senses;
        info.Text = $"六感点数  {Remaining}" + (draft.Delta.Sum > 0 ? $"    待确认 +{draft.Delta.Sum}" : "");
        info.AddThemeColorOverride("font_color",Remaining > 0 || draft.Delta.Sum > 0 ? Pink : Paper);
        foreach (var id in SenseRun.Order)
        {
            int i = (int)id, add = draft.Delta[id], level = senses.Levels[id]+add;
            var pos = center + Axis(i)*290;
            var vertex = Target(surface,"Vertex"+id,pos.X-100,pos.Y-37,200,74,() =>
            {
                selectedSense = id;
                Render();
            },radius:37);
            vertex.TooltipText = Names[i]+"　"+SenseNotes[i];
            if (selectedSense == id)
            {
                vertex.AddThemeStyleboxOverride("normal",Shape(new("6edbe727"),37,new("88dfe571")));
                defaultFocus = vertex;
            }
            vertex.AddThemeStyleboxOverride("hover",Shape(new("8eeff342"),37));
            Caption(vertex,Names[i],22,Palette[i],44,3,112,32);
            Caption(vertex,add > 0 ? $"Lv.{level} (+{add})" : $"Lv.{level}",add > 0 ? 19 : 26,
                add > 0 ? Pink : Colors.White,42,34,116,36);
            PointButton(vertex,id,false,!CanEdit || add == 0);
            PointButton(vertex,id,true,!CanEdit || Remaining <= 0 || level >= SenseRun.Cap);
        }
        Caption(surface,"虚线：30级兼具　外圈：99级上限　长按 ＋/－ 连续调整",20,Quiet,0,650,836,34);
        int changes = draft.Delta[selectedSense];
        int projected = senses.Levels[selectedSense]+changes;
        string title = $"{Names[(int)selectedSense]}   Lv.{projected}" + (changes > 0 ? $"  (+{changes})" : "");
        Caption(surface,title,29,Ice,0,690,600,44,HorizontalAlignment.Left);
        var box = Plate(surface,0,738,600,166,new("0a1f2e8c"),18,new("84e9f047"));
        var shared = SharedPlay.For(owner);
        var effective = senses.Levels.Effective(selectedSense,shared?.SenseBoost ?? AllRounder.None,shared?.Outgoing < 1);
        string rules = LocString.GetIfExists("card_keywords",$"HBRGO_SIX_SENSE.{selectedSense}.menuDescription")
            ?.GetFormattedText() ?? SenseNotes[(int)selectedSense];
        if (effective != senses.Levels[selectedSense]) rules += $"\n当前战斗等级  {effective:0.##}";
        var detail = Caption(box,rules,20,Paper,16,12,568,142,HorizontalAlignment.Left);
        detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        detail.VerticalAlignment = VerticalAlignment.Top;
        bool disabled = !CanEdit || draft.Delta.Sum == 0;
        if (!disabled)
        {
            var reset = Target(surface,"Reset",624,754,212,56,() =>
            {
                draft = new(manual.SixSenseAllocationRevision);
                notice = "";
                Render();
            },radius:28);
            reset.AddThemeStyleboxOverride("hover",Shape(Sheet,28,Aqua));
            Caption(reset,"撤销调整",21,Quiet,0,0,212,56);
        }
        var confirm = Target(surface,"Commit",624,832,212,72,() =>
        {
            int revision = manual.SixSenseAllocationRevision;
            bool ok = ManualActions.Assign(owner,draft);
            if (ok && afterClose != null) submittedRevision = revision;
            notice = ok ? "已提交六感分配。" : "分配未生效，请核对现有点数。";
            Render();
        },disabled,36);
        confirm.AddThemeStyleboxOverride("normal",Shape(Aqua,36,Ice,2));
        confirm.AddThemeStyleboxOverride("hover",Shape(Ice,36,Colors.White,2));
        confirm.AddThemeStyleboxOverride("disabled",Shape(new("384e5b"),36,new("749399")));
        Caption(confirm,ManualActions.Waiting(owner) ? "确认中…" : "确定",32,disabled ? Quiet : Ink,0,0,212,72);
    }
}
