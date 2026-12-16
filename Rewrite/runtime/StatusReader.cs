using System.Text.Json;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Hotaru;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Shared;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using static HBRGOSakiMod.Runtime.HudStyle;

namespace HBRGOSakiMod.Runtime;

internal sealed class StatusReader
{
    internal readonly List<StatusMark> Rows = [];
    private readonly HashSet<string> native = [];
    internal void Add(string id, decimal value, string detail = "", string art = "")
    {
        if (value <= 0 || native.Contains(id + "_POWER")) return;
        Rows.Add(new StatusMark(id, value, detail, art));
    }

    internal void Flag(string id, bool active, string art = "")
    {
        if (active) Add(id, 1, "", art);
    }

    internal void Read(Creature unit)
    {
        Rows.Clear();
        native.Clear();
        foreach (var power in unit.Powers) native.Add(power.Id.Entry.Split('-')[^1]);
        if (unit.IsEnemy)
        {
            if (WorldBattle.Enemies(unit) is not { } board) return;
            var stats = board.Read(unit);
            if (stats.Dp > 0)
                Add("HIGH_DIMENSIONAL_SHELL", stats.Dp, $"DP  {stats.Dp:0} / {stats.MaxDp:0}");
            Add("BREAK", stats.BreakTurns);
            if (stats.BreakTurns > 0 || stats.DestructionPercent > 100)
                Add("DESTRUCTION_RATE", stats.DestructionPercent,
                    $"{stats.DestructionPercent:0.##}% / {stats.DestructionLimit:0.##}%");
            foreach (var ally in board.Battle.Players)
                Add("SPIRIT_TALISMAN", GardenContent.State(ally).Talismans.GetValueOrDefault(unit));
            return;
        }
        if (unit.Player is not { } owner || SharedPlay.For(owner) is not { } s) return;
        var f = StarterHost.StatusOf(owner);
        var hotaru = owner.GetRelic<Millsage>()?.Live;
        if (f != null)
        {
            Add("SWORDHEART", f.Swordhearts, $"{f.Swordhearts} / {(f.Has(Card.SwordheartClarity) ? 14 : 7)}");
            Flag("MAGIC_SWORD_MODE", f.MagicMode);
            Flag("WILD_DANCE_DUAL", f.DanceDual);
            Flag("WILD_DANCE_BOW", f.DanceBow);
            Flag("TUNING_DUAL", f.TunedDual);
            Flag("TUNING_BOW", f.TunedBow);
            Flag("DUET", f.Echo != Form.Normal);
            foreach (var (power, value) in f.Powers.OrderBy(kv => kv.Key))
                Add(JsonNamingPolicy.SnakeCaseUpper.ConvertName(power.ToString()), value);
        }
        if (f != null || s.Mode != Requirement.None)
            Add(StarterHost.CurrentMode(owner) switch
            {
                Requirement.Dual => "REPTURE_DUAL_SWORDS", Requirement.Bow => "REPTURE_BOW",
                Requirement.Scythe => "RAPTURE_SCYTHE", _ => "NORMAL_STATE"
            }, 1);
        Add("CHARGE", hotaru?.Charge ?? f?.Charge ?? s.Charge);
        hotaru?.ReadStatus(this);
        ThirtyABridge.Battle(owner)?.ReadStatus(this);
        Add("CRIMSON_BLADE_FLOW", s.Crimson);
        Add("FATE", s.FateDraw);
        Add("ACCELERATION", s.Acceleration);
        Add("PROTAGONIST_PRIVILEGE", s.Penalty);
        Add("MAID_CULTIVATION", s.Maids);
        Add("MOONLIGHT_REPLAY", s.Moonlight);
        Add("SING_TOGETHER", s.Song == 0 ? s.Preparation : 0);
        Flag("PREPARATION", s.Song == 0 && s.Preparation > 0);
        Flag("BLUE_SKY", s.BlueSkyBonus > 0);
        Add("HIGH_SONG", s.Song, $"{s.Song} / {s.SongCap}");
        Add("LOST_MELODY", s.LostMelody);
        Add("MIMIC_REMINISCENCE_TEMPORARY_STRENGTH", s.TemporaryStrength);
        Add("MIMIC_REMINISCENCE_TEMPORARY_DEXTERITY", s.TemporaryDexterity);
        Flag("BLUE_SKY_GUARD", s.Guard);
        Flag("TINY_MOMENTS", s.TinyMoments);
        Flag("NEXT_CRITICAL_SUCCESS", s.Guaranteed);
        Flag("UNFETTERED", s.Unfettered);
        Flag("DAMAGE_TRANSFER", s.Transfer);
        Flag("ENERGY_DRAIN", s.Draining);
        Flag("POWER_RELEASE", s.Released);
        Flag("FOCUSED_SHOT", s.Focus);
        Flag("LAST_STAND", s.LastStandDraw > 0);
        Flag("SYNERGY", s.Synergy);
        Flag("LOLI_FORM", s.Outgoing < 1);
        var g = GardenContent.State(owner);
        Add("HBR_MORALE", g.Morale, $"+{g.Morale * 5}%", "hbr_attack_up_power");
        Add("HBR_INTEL", g.Intel, $"+{g.Intel * 5}%", "ui/thirty_one_d/scout_badge");
        Add("HBR_FAITH", g.Faith, art: "tiny_moments_power");
        Add("PROTECTIVE_CHARM", g.Amulets, art: "hbr_defense_up_power");
        Add("STRONGEST_SHIELD", g.Shield);
        Flag("LOST_STAR_SONG_SUPPORT", g.Active.Contains(Member.Tomori) && s.SongStart > 1);
        Add("HBR_COMBO_SMALL", g.Combo + s.Combos);
        Add("HBR_NEGATIVITY", g.Negative, Tr("剩余回合", "Turns remaining"), "hbr_calamity_power");
        Add("YINGXIA_REGENERATION_FORMATION", g.FormationTurns, art: "hbr_defense_up_power");
        Add("HBR_DEFENSE_UP", g.Protection, $"{g.ProtectionTurns}", "hbr_defense_up_power");
        Flag("NIINA_MAKEUP", g.Makeup, "hbr_attack_up_power");
        Flag("MINDS_EYE", g.Eye);
        Add("SCREAM_BLOCK_BOOST", g.BlockBonus ? 25 : 0, art: "hbr_defense_up_power");
        if (g.Percent + s.AttackBoost > 0)
            Add("HBR_ATTACK_UP", g.Percent + s.AttackBoost,
                Tr($"本回合 +{g.TurnUp}%    本场 +{g.Permanent}%", $"Turn +{g.TurnUp}%    Battle +{g.Permanent}%"), "hbr_attack_up_power");
    }
}

public sealed partial class StarterHost
{
    internal static Situation? StatusOf(Player player) =>
        Sessions.TryGetValue(player, out var host) && host.Active ? host.fighter.Snapshot(0) : null;
}

internal sealed partial class PhantomBattle
{
    internal void ReadStatus(StatusReader r)
    {
        r.Add("PHANTOM_NEXT_ATTACK_BONUS_SEGMENTS", extraHits);
        r.Add("PHANTOM_ATTACK_TO_BLOCK", shieldInstead);
        r.Add("PHANTOM_DEFERRED_BLOCK", pendingBlock);
        r.Add("CHARGE_IN_RESERVE_NEXT_TURN", nextCharge);
        r.Flag("PHANTOM_NEXT_ATTACK_ALL_ENEMIES", sweep);
        foreach (var (song, count) in powers.OrderBy(kv => kv.Key))
            r.Add(JsonNamingPolicy.SnakeCaseUpper.ConvertName(song.ToString()), count);
    }
}

internal sealed partial class HotaruCombat
{
    internal void ReadStatus(StatusReader r)
    {
        const string icon = "hbr_attack_up_power";
        r.Add("HOTARU_DAMAGE_AMPLIFICATION", Run.Permanent + damageBuff, art: icon);
        r.Add("HOTARU_TURN_DAMAGE_AMPLIFICATION", turnBuff, art: icon);
        r.Add("HOTARU_WAIT_OPPORTUNITY", randomActivations, art: "charge_power");
        r.Add("HOTARU_ECHO_LOCATION", rhythm.Echo, art: "next_roll_bonus_power");
        r.Add("HOTARU_SIDE_BY_SIDE", rhythm.DamageOnly, art: icon);
        r.Add("HOTARU_LINGERING_ECHO", rhythm.Lingering, art: "next_roll_bonus_power");
        r.Add("HOTARU_ONLY_THIS_BEAT", rhythm.RollPercent, art: "next_roll_bonus_power");
        r.Add("HOTARU_CERTAIN_VOICE", rhythm.Certain, art: "next_critical_success_power");
        r.Add("HOTARU_FIRST_BEATS", rhythm.FirstBeatsGain, art: icon);
        r.Add("HOTARU_FINGERTIP_HABIT", rhythm[Move.FingertipHabit, "BaseGain"], art: icon);
        r.Add("HOTARU_TRIPLE_SILENCE", rhythm[Move.TripleSilence, "Percent"], art: icon);
        r.Add("HOTARU_INCOMPLETE_CHORD", rhythm[Move.IncompleteChord, "Percent"], art: icon);
        r.Add("HOTARU_UNFADING_SCARS", rhythm[Move.UnfadingScars, "EffectPercent"], art: "fragile_power");
        r.Add("HOTARU_THIRD_KNOCK", rhythm[Move.ThirdKnock, "Activations"], art: "charge_power");
        r.Add("HOTARU_THREE_BREATHS", rhythm[Move.ThreeBreaths], art: "charge_power");
        r.Add("HOTARU_INHERIT_ANSWER", rhythm[Move.InheritAnswer], art: "charge_power");
    }
}
