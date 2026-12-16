using System.Globalization;
using System.Text.RegularExpressions;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Localization;

namespace HBRGOSakiMod.Runtime;

public abstract partial class GardenCard
{
    // Keys are the localized parameters for each actor, including all optional upgrade lines.
    private static readonly string[] Fields =
    [
        "BlockDisplay BlockSkillDetail DamageDisplay DamageSkillDetail FaceHits1",
        "DamageDisplay DamageSkillDetail ImprovisationEffect MatchaHits",
        "",
        "",
        "",
        "",
        "DamageDisplay DamageSkillDetail FaceHits1 LegendHits LegendTarget",
        "FragileDuration FragilePowerPercent",
        "FaceFragile20",
        "ResourceRecovery",
        "AttackUpPercentDisplay",
        "BugHits BugTarget DamageDisplay DamageSkillDetail",
        "DamageDisplay DamageSkillDetail DreamHits DreamTarget FaceHits1 FixedFragileTwoPercent FragileDuration HammerEffect",
        "ByakkoHits DamageDisplay DamageSkillDetail FaceHits FaceSelfAttackUp50",
        "AoiChecks FaceAttackUp30",
        "DamageDisplay DamageSkillDetail FaceAttackUp30 FaceHits IchigoHits IchigoNoDpBonus",
        "DamageDisplay DamageSkillDetail FaceHits SumomoHits SumomoTarget",
        "FaceFragile46_875 SpiritHealthPercent",
        "FaceFragile46_875 FaceFreshAttackUp FaceFreshRecipients",
        "DamageDisplay DamageSkillDetail FaceHits YamawakiCount YamawakiHits YamawakiHpBonus YamawakiTarget",
        "BungoDpBonus BungoServantsText DamageDisplay DamageSkillDetail FaceHits1",
        "DamageDisplay DamageSkillDetail FaceHits KanzakiCurrent KanzakiDestruction KanzakiHits",
        "FaceFragile46_875 MikoTarget MikoVulnerable",
        "DpRecoveryPercent FaceAttackUp30 FaceDefenseUp30",
        "MariMembership",
        "DamageDisplay DamageSkillDetail FaceAttackUp75 FaceHits MisatoAttackUp MisatoGrowthText",
        "DyePercent",
        "DamageDisplay DamageSkillDetail FaceHits FubukiCurrent FubukiDefense FubukiDpCost FubukiHits",
        "RecoveryPercent RecoveryTarget",
        "AkariCurrent AkariHits AkariTarget DamageDisplay DamageSkillDetail FaceAttackUp65 FaceHits",
        "AinaDestruction DamageDisplay DamageSkillDetail FaceFragile42 FaceHits",
        "FaceAttackUp65 FaceDefenseUp15 FaceDefenseUp50 FaceFragile42",
        "DamageDisplay DamageSkillDetail FaceHits NiinaTarget",
        "DamageDisplay DamageSkillDetail FaceHits MinoriHits MinoriTarget",
        "DamageDisplay DamageSkillDetail FollowupDamageDisplay FollowupDamageSkillDetail YotsuhaAttackUp YotsuhaResting",
        "DamageDisplay DamageSkillDetail FaceFragile42 FaceHits3 IsuzuDestruction",
        "DamageDisplay DamageSkillDetail FaceSelfAttackUp75",
        "DamageDisplay DamageSkillDetail FaceAttackUp30",
        "DamageDisplay DamageSkillDetail FaceFragile42 FaceHits2 MiyaArrowDamageDisplay MiyaArrowDamageSkillDetail",
        "DamageDisplay DamageSkillDetail FaceHits1 FaceSelfDefenseUp30",
        "DamageDisplay DamageSkillDetail FaceHits FaceHits3 SatomiFestivalDamageDisplay SatomiFestivalDamageSkillDetail",
        "FaceAttackUp65",
        "FaceHits1 FaceHits2 HisameGunDamageDisplay HisameGunDamageSkillDetail HisameSwordDamageDisplay HisameSwordDamageSkillDetail",
        "DamageDisplay DamageSkillDetail FaceHits2 YanagiPiles",
        "DamageDisplay DamageSkillDetail FaceDpDefenseDown50 FaceHits4",
        "DamageDisplay DamageSkillDetail FaceHits3 HanamuraAttackUp HanamuraRecipients",
        "DamageDisplay DamageSkillDetail FaceHits3 MatsuokaCardCombo MatsuokaCardRecipients MatsuokaDefense",
        "CondemnationThreshold DamageDisplay DamageSkillDetail FaceAttackUp75 FaceHits4",
        "DamageDisplay DamageSkillDetail FaceDpDefenseDown60 KurosawaLeading",
        "DamageDisplay DamageSkillDetail FaceHits4 FaceSelfAttackUp40",
        "DamageDisplay DamageSkillDetail FaceHits1 FaceSelfAttackUp50",
        "DamageDisplay DamageSkillDetail FaceHits2",
        "DamageDisplay DamageSkillDetail FaceHits3 FaceSelfDefenseUp30 VritikaFollowupDamageDisplay VritikaFollowupDamageSkillDetail",
        "DamageDisplay DamageSkillDetail FaceHits2 FaceSelfAttackUp40 FaceSelfAttackUp60 FaceSelfDefenseUp40 FormationCount",
        "CharlottaDamageDisplay CharlottaDamageSkillDetail CharlottaX FaceFragile42 FaceHits3",
        "",
    ];

    internal string SkillTitle(int index) =>
        LocString.GetIfExists("cards", Entry.Key + ".upgrade_effect_title." + index)?.GetFormattedText() ?? ("升级 " + (index+1));

    internal string SkillDescription(int index)
    {
        var key = Entry.Key + ".upgrade_effect." + index;
        var line = Actor == Member.Nanami && IsMutable && Owner?.Character is HbrgoSaki30A
            ? LocString.GetIfExists("cards", key + ".30a") ?? LocString.GetIfExists("cards", key)
            : LocString.GetIfExists("cards", key);
        if (line == null) return SkillTitle(index);
        DynamicVars.AddTo(line);
        string prefix = IsMutable ? Owner?.Character switch
        {
            HbrgoHotaru => "hbrgohotaru", HbrgoSaki30A => "hbrgosaki30a", _ => "hbrgosaki"
        } : "hbrgosaki";
        line.Add("energyPrefix", prefix);
        Populate(line);
        return line.GetFormattedText();
    }

    protected override void AddExtraArgsToDescription(LocString text)
    {
        base.AddExtraArgsToDescription(text);
        Populate(text);
        string upgrades = string.Join("\n", UpgradeEffectOrder.Take(CurrentUpgradeLevel).Select(SkillDescription));
        text.Add("UpgradeEffects", upgrades.Length == 0 ? "" : "\n" + upgrades);
    }

    private void Populate(LocString text)
    {
        var current = IsMutable && Owner?.Creature.CombatState != null
            ? GardenContent.Preview(Owner, this) : new Measure { X = 1 };
        var shot = Volley.For(Entry, Effects, current);
        string target = shot.Area ? "所有敌人" : "目标";
        foreach (string key in Fields[(int)Actor].Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string value = key switch
            {
                "DamageDisplay" or "CharlottaDamageDisplay" => shot.Strike.Units.ToString("0.##", CultureInfo.InvariantCulture),
                "BlockDisplay" => "10", "ResourceRecovery" => "10", "AttackUpPercentDisplay" => "20",
                "HisameGunDamageDisplay" => "3.6", "HisameSwordDamageDisplay" => "19.5",
                "SatomiFestivalDamageDisplay" => "12", "MiyaArrowDamageDisplay" => "6.42",
                "FollowupDamageDisplay" or "VritikaFollowupDamageDisplay" => "3",
                "AoiChecks" => U(0) ? "2" : "1",
                "AkariTarget" or "LegendTarget" or "BugTarget" or "DreamTarget" or "MikoTarget"
                    or "MinoriTarget" or "YamawakiTarget" or "SumomoTarget" or "NiinaTarget" => target,
                "FaceHits3" when Actor == Member.Shiki => "1",
                "FaceHits" or "AkariHits" or "MatchaHits" or "BugHits" or "IchigoHits" or "KanzakiHits"
                    or "YamawakiHits" or "FubukiHits" or "MinoriHits" or "SumomoHits" or "ByakkoHits" => shot.Hits.ToString(),
                "LegendHits" or "DreamHits" => HasEnergyCostX ? "X" : shot.Hits.ToString(),
                "CharlottaX" => (current.X + (U(0) ? 1 : 0) + (U(5) ? Math.Min(2, current.PriorMemories) : 0)).ToString(),
                "FaceFragile46_875" or "FragilePowerPercent" => "46.875", "FixedFragileTwoPercent" => "37.5",
                "BungoDpBonus" => U(1) ? "60" : "30", "MisatoAttackUp" => U(1) ? "75" : "35",
                "CondemnationThreshold" => U(1) ? "20" : "10", "DpRecoveryPercent" => "15",
                "YamawakiCount" => current.Servants.ToString(), "KurosawaLeading" => U(3) ? "50" : "20",
                "YamawakiHpBonus" => U(3) && current.Servants >= 3 ? "50" : "30",
                "IchigoNoDpBonus" => U(3) ? "50" : "30", "RecoveryPercent" => U(1) ? "30" : "20",
                "AinaDestruction" or "IsuzuDestruction" or "KanzakiDestruction" =>
                    shot.Strike.DestructionGainMultiplier.ToString("0.##", CultureInfo.InvariantCulture),
                "FaceFreshAttackUp" => FreshStrength().ToString(CultureInfo.InvariantCulture), "FaceFreshRecipients" => U(2) ? "我方全体获得" : "给予一名队友",
                "FormationCount" => U(6) ? "2" : "1", "FragileDuration" => "1回合",
                "FubukiDefense" => U(2) ? "2" : "1", "FubukiDpCost" => U(0) ? "5" : "10",
                "HanamuraAttackUp" => OrchestraStrength().ToString(CultureInfo.InvariantCulture),
                "HanamuraRecipients" => U(2) ? "我方全体" : "选择1名我方单位，使其",
                "MatsuokaCardCombo" => U(6) ? "连击（中）" : "连击（小）",
                "MatsuokaCardRecipients" => U(3) ? "我方全体" : "你", "MatsuokaDefense" => "30",
                "MikoVulnerable" => "2", "RecoveryTarget" => U(1) ? "我方全体" : "一名友方",
                "SpiritHealthPercent" => U(6) ? "60" : "30", "DyePercent" => U(2) ? "50" : "30",
                "YanagiPiles" => U(3) ? "抽牌堆或弃牌堆" : "抽牌堆",
                "YotsuhaAttackUp" => U(0) ? "75" : "50",
                _ when key.StartsWith("Face", StringComparison.Ordinal) => Regex.Match(key, @"\d+$").Value,
                _ => ""
            };
            text.Add(key, value);
        }
    }
}
