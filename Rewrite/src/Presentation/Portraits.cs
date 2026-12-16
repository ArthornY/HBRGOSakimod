using HBRGOSakiMod.Cards;
using HBRGOSakiMod.ThirtyA;

namespace HBRGOSakiMod.Presentation;

public static class Portraits
{
    private static readonly HashSet<Card> Illustrated =
    [
        Card.ChihayaClassmate, Card.FragileDoubleStrike, Card.NextTurnEnergyStrike, Card.QuickSwitch,
        Card.RestTime, Card.SwallowReversal, Card.BladeDance, Card.ChargeStrike, Card.Fragile,
        Card.MagicSwordEnhancement, Card.MagicSwordSharing, Card.OverclockUpgrade, Card.PerTurnCharge,
        Card.RapidCharge, Card.RollBoostStrike, Card.SakuraRain, Card.SniperMode, Card.Swift, Card.Teleport,
        Card.ChargeBurst, Card.DoublePowers, Card.DualSwordsEnhancement, Card.EatPassersby, Card.Meditation,
        Card.StrongShot, Card.SwitchingSlash, Card.SwordheartClarity, Card.MagicSwordLuckySeven,
        Card.MagicSwordLuckySevenOpening, Card.Feint, Card.MagicSwordMode
    ];

    private static readonly HashSet<Song> Phantom =
    [
        Song.MimicCursedScythe, Song.StrengthAmplification, Song.CommandStrike, Song.Obsessive, Song.AlreadyWeightless,
        Song.Embrace, Song.JoyfulCaptive, Song.Deliberation, Song.SoulImpact, Song.TogetherAtTheEnd, Song.MemoryReflux,
        Song.AwaitingEcho, Song.EchoSlash, Song.StandAlone, Song.ShelterTheAfterimage, Song.StandInFront,
        Song.ActInYourStead, Song.ArcSweep, Song.LoneAssault, Song.GatherWarmth, Song.ChargeInReserve,
        Song.PierceTheSilence, Song.RefuseToLeave, Song.SilentOffering, Song.UnbrokenRemnant, Song.BorrowLifeTogether,
        Song.ScorchingImpatience, Song.CoordinatedAttack, Song.Sweep, Song.CastEverythingAside, Song.MercyAndCompassion,
        Song.AtTheBeginning, Song.FallingContinually, Song.Restless, Song.VisitingPain, Song.NeverEnding,
        Song.TranscendSelf, Song.PainOfHellfire, Song.UglyEnding, Song.TowardTheEnd, Song.DevoutPrayer,
        Song.AllThingsInNature, Song.OverflowingSorrow, Song.OpenDestiny, Song.Gluttony,
        Song.NowIsTheTimeToReign, Song.EcstaticCorridor
    ];
    public static string Face(Definition spec, Form current)
    {
        string image = spec.Id switch
        {
            Card.Strike when current == Form.Dual => "strike_31o_dual_swords_hbrgo_saki.png",
            Card.Strike when current == Form.Bow => "strike_31o_bow_hbrgo_saki.png",
            Card.Strike => "strike_31o_fist_hbrgo_saki.png",
            Card.Defend => "defend_30a_31o_hbrgo_saki.png",
            Card.Anoko => "anoko_hbrgo_saki.jpg",
            _ when Illustrated.Contains(spec.Id) => spec.Key.ToLowerInvariant() + ".png",
            _ => "memory_corridor_hbrgo_saki.png"
        };
        return image;
    }

    public static string Face(Score sheet) => Phantom.Contains(sheet.Id) ?
        sheet.Key.ToLowerInvariant() + ".png" : "memory_corridor_hbrgo_saki.png";

    public static string Scene(string id) => id switch
    {
        "GOLD_HOPPER" => "gold_hopper_alpha",
        "RED_CRIMSON_BOSS_MONSTER" => "red_crimson_boss",
        "NARARA_SHIBA_BOSS_MONSTER" => "narara_shiba",
        _ => id.ToLowerInvariant()
    };
}
