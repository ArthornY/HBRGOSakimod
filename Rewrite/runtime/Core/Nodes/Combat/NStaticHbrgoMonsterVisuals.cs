using System.Runtime.CompilerServices;
using Godot;
using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace HBRGOSakiMod.Runtime
{
    public abstract partial class WorldMonster
    {
        internal int VisualPhase => CompletedLives + 1;
        internal bool HasNextPhase => VisualPhase < profile.Lives;
    }
}

namespace HBRGOSakiMod.Core.Nodes.Combat
{
    public partial class NStaticHbrgoMonsterVisuals : NCreatureVisuals
    {
        [Export] public float TargetHeight { get; set; } = 240;
        [Export] public float MaxWidth { get; set; } = 360;
        [Export] public float MinBoundsWidth { get; set; }
        [Export] public float VisualBottomY { get; set; } = -12;

        protected readonly record struct Frame(string? Sprite, string? Background = null, float X = .5f,
            float Y = .3f, float Width = 375, float Focus = .5f, float Floor = .85f, float Shift = 0);

        private static readonly ConditionalWeakTable<NCombatRoom, Stage> Rooms = new();
        private sealed class Stage
        {
            internal readonly HashSet<NStaticHbrgoMonsterVisuals> Participants = [];
            internal bool WasVisible;
        }

        private Creature? subject;
        private NCreature? actor;
        private NCombatRoom? room;
        private Stage? stage;
        private TextureRect? canvas;
        private Tween? fade;
        private Sprite2D? picture;
        private Texture2D? background;
        private Frame last;
        private bool split;
        private Vector2 lastSize;

        public override void _Ready()
        {
            base._Ready();
            actor = GetParent() as NCreature;
            subject = actor?.Entity;
            picture = GetNodeOrNull<Sprite2D>("%Visuals");
            for (Node? ancestor = actor; ancestor != null; ancestor = ancestor.GetParent())
                if (ancestor is NCombatRoom found) { room = found; break; }
            if (subject != null) subject.Died += OnDied;
            if (picture?.Texture != null) Fit(picture);
            SetProcess(subject != null && (subject.Monster is FlatHand || GetType() != typeof(NStaticHbrgoMonsterVisuals)));
        }

        public override void _ExitTree()
        {
            if (subject != null) subject.Died -= OnDied;
            fade?.Kill();
            fade = null;
            if (GodotObject.IsInstanceValid(canvas)) canvas!.QueueFree();
            if (stage != null && stage.Participants.Remove(this) && stage.Participants.Count == 0 &&
                GodotObject.IsInstanceValid(room) && GodotObject.IsInstanceValid(room!.Background))
                room.Background.Visible = stage.WasVisible;
            stage = null;
            room = null;
            actor = null;
            subject = null;
            picture = null;
            canvas = null;
            background = null;
            last = default;
            lastSize = default;
            base._ExitTree();
        }

        private void OnDied(Creature fallen)
        {
            if (fallen.Monster is WorldMonster { HasNextPhase: true } && !fallen.HasPower<KozueSpiritPower>()) return;
            fade?.Kill();
            fade = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
            fade.TweenProperty(this, "modulate:a", 0, 1);
            if (GodotObject.IsInstanceValid(canvas)) fade.Parallel().TweenProperty(canvas, "modulate:a", 0, 1);
        }

        public void SetVisualTexture(Texture2D texture)
        {
            picture ??= GetNodeOrNull<Sprite2D>("%Visuals");
            if (picture == null || texture == null) return;
            picture.Texture = texture;
            Modulate = Colors.White;
            Fit(picture);
        }

        private void Fit(Sprite2D body)
        {
            var pixels = body.Texture.GetSize();
            if (pixels.X <= 0 || pixels.Y <= 0) return;
            float ratio = Math.Min(MaxWidth / pixels.X, TargetHeight / pixels.Y);
            Place(this, body, new(0, VisualBottomY), new(ratio, ratio), MinBoundsWidth, 24);
        }

        internal static void Place(NCreatureVisuals root, Sprite2D visual, Vector2 feet, Vector2 scale,
            float minimumWidth, float intentGap)
        {
            var size = visual.Texture.GetSize() * scale.Abs();
            var center = feet - Vector2.Down * (size.Y * .5f);
            var head = feet - Vector2.Down * size.Y;
            visual.Position = center;
            visual.Scale = scale;
            if (root.GetNodeOrNull<Control>("%Bounds") is { } box)
            {
                box.Size = new(Math.Max(minimumWidth, size.X), size.Y);
                box.Position = center - box.Size * .5f;
            }
            if (root.GetNodeOrNull<Marker2D>("%CenterPos") is { } point) point.Position = center;
            if (root.GetNodeOrNull<Marker2D>("%TalkPos") is { } speech) speech.Position = head - Vector2.Down * (intentGap / 2);
            if (root.GetNodeOrNull<Marker2D>("%IntentPos") is { } cue) cue.Position = head - Vector2.Down * intentGap;
        }

        protected static bool HasShield(Creature unit)
        {
            if (unit.PetOwner != null) return unit.GetPowerAmount<PhantomHighDimensionalShellPower>() > 0 ||
                unit.GetPowerAmount<KozueSpiritShellPower>() > 0;
            return unit.IsEnemy && WorldBattle.Enemies(unit)?.Read(unit).Dp > 0;
        }

        protected virtual Frame SelectFrame(Creature unit)
        {
            if (unit.Monster is not FlatHand hand) return default;
            int phase = Math.Clamp(hand.VisualPhase, 1, 3);
            string suffix = HasShield(unit) ? "" : "_shell_broken";
            var file = $"res://images/backgrounds/hbrgo_flat_hand/flat_hand_phase{phase}{suffix}.png";
            return new(null, file, .53125f, .40463f, 250, phase switch { 1 => .55f, 2 => .53f, _ => .63f });
        }

        private static Texture2D? Fetch(string? path) => path != null && ResourceLoader.Exists(path)
            ? ResourceLoader.Load<Texture2D>(path) : null;

        public override void _Process(double delta)
        {
            if (subject == null || actor == null || !actor.IsNodeReady()) return;
            var next = SelectFrame(subject);
            if (next != last)
            {
                last = next;
                background = room?.SceneContainer != null ? Fetch(next.Background) : null;
                if (background == null && Fetch(next.Sprite) is { } sprite) SetVisualTexture(sprite);
                lastSize = default;
            }
            if (background == null || room?.SceneContainer == null)
            {
                if (picture != null) picture.Visible = true;
                if (canvas != null) canvas.Visible = false;
                return;
            }
            if (canvas == null) Attach(room);
            if (picture != null) picture.Visible = false;
            bool allied = subject.PetOwner != null;
            bool half = stage!.Participants.Any(n => n.subject is { IsAlive: true } unit && (unit.PetOwner != null) != allied);
            var area = room.GetGlobalRect();
            if (area.Size.X <= 0 || area.Size.Y <= 0) return;
            if (lastSize != area.Size || split != half)
            {
                split = half;
                lastSize = area.Size;
                Crop(background, area.Size, allied);
            }
            canvas!.Visible = true;
            canvas.GlobalPosition = area.Position + (split && !allied ? Vector2.Right * (area.Size.X / 2) : Vector2.Zero);
            var scene = room.SceneContainer.GetGlobalRect();
            if (!allied || !half) AlignAllies(room, scene.Position.Y + scene.Size.Y * next.Floor);
            AlignBoss(actor, scene, allied);
        }

        private void Attach(NCombatRoom host)
        {
            stage = Rooms.GetOrCreateValue(host);
            if (stage.Participants.Count == 0 && host.Background != null)
            {
                stage.WasVisible = host.Background.Visible;
                host.Background.Visible = false;
            }
            stage.Participants.Add(this);
            canvas = new TextureRect
            {
                Name = "BossBackdrop", ZIndex = host.SceneContainer.ZIndex - 1,
                MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered
            };
            host.AddChild(canvas);
        }

        // Crop the existing texture around the character. In a mirrored boss fight
        // each side owns one half of the room without changing the source texture.
        private void Crop(Texture2D texture, Vector2 size, bool allied)
        {
            var view = new Vector2(size.X * (split ? .5f : 1), size.Y);
            var image = texture.GetSize();
            var source = view / Math.Max(view.X / image.X, view.Y / image.Y);
            float x = split ? image.X * last.Focus - source.X * .5f :
                (image.X - source.X) * .5f - source.X * last.Shift;
            canvas!.Texture = new AtlasTexture
            {
                Atlas = texture, FilterClip = true,
                Region = new Rect2(new Vector2(Math.Clamp(x, 0, Math.Max(0, image.X - source.X)),
                    Math.Max(0, (image.Y - source.Y) * .5f)), source)
            };
            canvas.Size = view;
            canvas.FlipH = allied;
        }

        private static void AlignAllies(NCombatRoom host, float floor)
        {
            foreach (var player in host.CreatureNodes)
            {
                if (player.Entity?.IsPlayer != true || player.Visuals?.Bounds is not { } bounds) continue;
                var delta = Vector2.Down * (floor - bounds.GetGlobalRect().End.Y);
                if (Math.Abs(delta.Y) > .5f)
                {
                    player.GlobalPosition += delta;
                    foreach (var pet in host.CreatureNodes)
                        if (pet.Entity?.PetOwner?.Creature == player.Entity) pet.GlobalPosition += delta;
                }
                var box = bounds.GetGlobalRect();
                var status = player.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar");
                if (status?.GetNodeOrNull<NHealthBar>("%HealthBar")?.HpBarContainer is { } bar)
                    PlaceStatus(status, bar, new(box.GetCenter().X - bar.Size.X / 2, box.Position.Y - 50 - bar.Size.Y));
            }
        }

        private static void PlaceStatus(NCreatureStateDisplay display, Control bar, Vector2 topLeft)
        {
            display.GlobalPosition += topLeft - bar.GlobalPosition;
            var row = bar.GetGlobalRect();
            var below = new Vector2(row.Position.X, row.End.Y + 4);
            if (display.GetNodeOrNull<Control>("%NameplateContainer") is { } nameplate)
            {
                nameplate.Size = new(bar.Size.X, nameplate.Size.Y);
                nameplate.GlobalPosition = below;
            }
            if (display.GetNodeOrNull<Control>("%PowerContainer") is { } powers)
                powers.GlobalPosition = below;
        }

        private void AlignBoss(NCreature node, Rect2 scene, bool allied)
        {
            var status = node.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar");
            var health = status?.GetNodeOrNull<NHealthBar>("%HealthBar");
            if (status == null || health?.HpBarContainer is not { } bar) return;
            float factor = allied ? .5f : 1;
            float width = last.Width * factor;
            float x = allied ? node.GlobalPosition.X - width / 2 : scene.Position.X + scene.Size.X * last.X + 300;
            float y = scene.Position.Y + scene.Size.Y * last.Y;
            var point = new Vector2(Math.Clamp(x, scene.Position.X, Math.Max(scene.Position.X, scene.End.X - width)), y);
            if (!Mathf.IsEqualApprox(bar.Size.X, width))
            {
                if (allied) health.UpdateWidthRelativeToReferenceValue(Math.Max(1, node.Entity.MaxHp), width);
                bar.Size = new(width, bar.Size.Y);
            }
            PlaceStatus(status, bar, point);
            var padding = new Vector2(last.Width == 250 ? 20 : 24, 52) * factor;
            var box = new Rect2(point - padding, new Vector2(width + 2 * padding.X, bar.Size.Y + 76 * factor));
            void Pin(Control? control)
            {
                if (control == null) return;
                control.Size = box.Size;
                control.PivotOffset = box.Size * .5f;
                control.GlobalPosition = box.Position;
            }
            Pin(Bounds);
            Pin(node.Hitbox);
            Pin(node.GetNodeOrNull<Control>("%SelectionReticle"));
            var center = point + bar.Size * .5f;
            float intentY = point.Y - 52 - 90;
            if (node.IntentContainer is { } icon)
                icon.GlobalPosition = new Vector2(center.X - icon.Size.X / 2, intentY);
            if (VfxSpawnPosition != null) VfxSpawnPosition.GlobalPosition = center;
            var head = new Vector2(center.X, intentY + (allied ? (node.IntentContainer?.Size.Y ?? 90) / 2 : 45));
            if (IntentPosition != null) IntentPosition.GlobalPosition = head;
            if (TalkPosition != null) TalkPosition.GlobalPosition = head;
        }
    }
}
