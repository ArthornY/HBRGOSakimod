using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Garden;

namespace HBRGOSakiMod.Runtime;

internal static partial class GardenContent
{
    internal static IReadOnlyList<Type> Types { get; } =
    [
        typeof(GardenTaki), typeof(GardenRana), typeof(GardenTomori), typeof(GardenAnon),
        typeof(GardenSoyo), typeof(GardenMutsumi), typeof(GardenRuka), typeof(GardenYuki),
        typeof(GardenMegumi), typeof(GardenTama), typeof(GardenTsukasa), typeof(GardenKaren),
        typeof(GardenTezukaSaki), typeof(GardenByakko), typeof(GardenErika), typeof(GardenIchigo),
        typeof(GardenSumomo), typeof(GardenKozue), typeof(GardenSeika), typeof(GardenWakki),
        typeof(GardenYayoi), typeof(GardenAdelheid), typeof(GardenMiko), typeof(GardenSeira),
        typeof(GardenMari), typeof(GardenMisato), typeof(GardenIroha), typeof(GardenFubuki),
        typeof(GardenRisa), typeof(GardenAkari), typeof(GardenAina), typeof(GardenIchiko),
        typeof(GardenNina), typeof(GardenMinori), typeof(GardenYotsuha), typeof(GardenIsuzu),
        typeof(GardenMua), typeof(GardenYuina), typeof(GardenMiya), typeof(GardenMonaka),
        typeof(GardenSatomi), typeof(GardenChie), typeof(GardenHisame), typeof(GardenMion),
        typeof(GardenKanata), typeof(GardenShiki), typeof(GardenChiroru), typeof(GardenInori),
        typeof(GardenMaki), typeof(GardenCarol), typeof(GardenIrene), typeof(GardenMaria),
        typeof(GardenVritika), typeof(GardenYingxia), typeof(GardenCharlotta), typeof(GardenNanami),
    ];
}

[CustomID("HER_SONG_IS_MY_SCREAM_HBRGO_SAKI")]
public sealed class GardenTaki() : GardenCard(Member.Taki);

[CustomID("MATCHA_PARFAIT_HBRGO_SAKI")]
public sealed class GardenRana() : GardenCard(Member.Rana);

[CustomID("LOST_STAR_SONG_HBRGO_SAKI")]
public sealed class GardenTomori() : GardenCard(Member.Tomori);

[CustomID("ANON_AID_HBRGO_SAKI")]
public sealed class GardenAnon() : GardenCard(Member.Anon);

[CustomID("SOYO_AID_HBRGO_SAKI")]
public sealed class GardenSoyo() : GardenCard(Member.Soyo);

[CustomID("HALF_BODY_HBRGO_SAKI")]
public sealed class GardenMutsumi() : GardenCard(Member.Mutsumi);

[CustomID("MY_LEGEND_BEGINS_HBRGO_SAKI")]
public sealed class GardenRuka() : GardenCard(Member.Ruka);

[CustomID("HELLO_WORLD_HBRGO_SAKI")]
public sealed class GardenYuki() : GardenCard(Member.Yuki);

[CustomID("SAVIOR_GRAND_ENTRANCE_HBRGO_SAKI")]
public sealed class GardenMegumi() : GardenCard(Member.Megumi);

[CustomID("WORLDS_FINEST_HBRGO_SAKI")]
public sealed class GardenTama() : GardenCard(Member.Tama);

[CustomID("MORE_THAN_ONE_TRUTH_HBRGO_SAKI")]
public sealed class GardenTsukasa() : GardenCard(Member.Tsukasa);

[CustomID("CRUSH_YOU_LIKE_A_BUG_HBRGO_SAKI")]
public sealed class GardenKaren() : GardenCard(Member.Karen);

[CustomID("SUMMER_GRASS_DREAM_HBRGO_SAKI")]
public sealed class GardenTezukaSaki() : GardenCard(Member.TezukaSaki);

[CustomID("BYAKKO_ROAR_HBRGO_SAKI")]
public sealed class GardenByakko() : GardenCard(Member.Byakko);

[CustomID("PEACEFUL_MEMORIES_HBRGO_SAKI")]
public sealed class GardenErika() : GardenCard(Member.Erika);

[CustomID("HELLFIRE_BURN_HBRGO_SAKI")]
public sealed class GardenIchigo() : GardenCard(Member.Ichigo);

[CustomID("FROZEN_MIST_MEOW_HBRGO_SAKI")]
public sealed class GardenSumomo() : GardenCard(Member.Sumomo);

[CustomID("INNOCENT_REQUIEM_HBRGO_SAKI")]
public sealed class GardenKozue() : GardenCard(Member.Kozue);

[CustomID("FRESH_DEATH_HBRGO_SAKI")]
public sealed class GardenSeika() : GardenCard(Member.Seika);

[CustomID("WORLD_IS_MY_LABORATORY_HBRGO_SAKI")]
public sealed class GardenWakki() : GardenCard(Member.Wakki);

[CustomID("WORLD_CONQUEST_HBRGO_SAKI")]
public sealed class GardenYayoi() : GardenCard(Member.Yayoi);

[CustomID("ITS_NINJA_SHOWTIME_HBRGO_SAKI")]
public sealed class GardenAdelheid() : GardenCard(Member.Adelheid);

[CustomID("IMMORTAL_RECOLLECTION_HBRGO_SAKI")]
public sealed class GardenMiko() : GardenCard(Member.Miko);

[CustomID("STARS_GUIDE_YOU_HBRGO_SAKI")]
public sealed class GardenSeira() : GardenCard(Member.Seira);

[CustomID("ALL_ORDERS_CONFIRMED_HBRGO_SAKI")]
public sealed class GardenMari() : GardenCard(Member.Mari);

[CustomID("TENGEN_BRILLIANT_MOVE_HBRGO_SAKI")]
public sealed class GardenMisato() : GardenCard(Member.Misato);

[CustomID("PAINT_THE_WORLD_MY_COLOR_HBRGO_SAKI")]
public sealed class GardenIroha() : GardenCard(Member.Iroha);

[CustomID("MAKE_A_CHANGE_KILL_YOURSELF_HBRGO_SAKI")]
public sealed class GardenFubuki() : GardenCard(Member.Fubuki);

[CustomID("ALWAYS_KEEP_YOUR_CHIN_UP_HBRGO_SAKI")]
public sealed class GardenRisa() : GardenCard(Member.Risa);

[CustomID("ACE_PLAYER_IS_NOT_ME_HBRGO_SAKI")]
public sealed class GardenAkari() : GardenCard(Member.Akari);

[CustomID("DIVE_AS_DEEP_AS_I_WANT_HBRGO_SAKI")]
public sealed class GardenAina() : GardenCard(Member.Aina);

[CustomID("ELDEST_OSHIMA_IS_HERE_HBRGO_SAKI")]
public sealed class GardenIchiko() : GardenCard(Member.Ichiko);

[CustomID("NARCISSISM_IS_FINE_HBRGO_SAKI")]
public sealed class GardenNina() : GardenCard(Member.Nina);

[CustomID("YOUR_COMBAT_DELIVERY_IS_HERE_HBRGO_SAKI")]
public sealed class GardenMinori() : GardenCard(Member.Minori);

[CustomID("ABSOLUTELY_NO_EFFORT_HBRGO_SAKI")]
public sealed class GardenYotsuha() : GardenCard(Member.Yotsuha);

[CustomID("OPEN_THE_LOCK_HBRGO_SAKI")]
public sealed class GardenIsuzu() : GardenCard(Member.Isuzu);

[CustomID("I_WILL_NOT_FALL_HBRGO_SAKI")]
public sealed class GardenMua() : GardenCard(Member.Mua);

[CustomID("NOBLESSE_OBLIGE_HBRGO_SAKI")]
public sealed class GardenYuina() : GardenCard(Member.Yuina);

[CustomID("EXORCISING_STRING_RESOUND_HBRGO_SAKI")]
public sealed class GardenMiya() : GardenCard(Member.Miya);

[CustomID("WIND_FOREST_FIRE_MOUNTAIN_HBRGO_SAKI")]
public sealed class GardenMonaka() : GardenCard(Member.Monaka);

[CustomID("HARVEST_BOUNTIFUL_GRAINS_HBRGO_SAKI")]
public sealed class GardenSatomi() : GardenCard(Member.Satomi);

[CustomID("CUTE_IS_INVINCIBLE_HBRGO_SAKI")]
public sealed class GardenChie() : GardenCard(Member.Chie);

[CustomID("SLASH_IF_CLOSE_HBRGO_SAKI")]
public sealed class GardenHisame() : GardenCard(Member.Hisame);

[CustomID("AS_THE_YOUNG_LADY_COMMANDS_HBRGO_SAKI")]
public sealed class GardenMion() : GardenCard(Member.Mion);

[CustomID("LET_ME_SHOW_YOU_CLASS_HBRGO_SAKI")]
public sealed class GardenKanata() : GardenCard(Member.Kanata);

[CustomID("THIS_IS_MY_STAGE_HBRGO_SAKI")]
public sealed class GardenShiki() : GardenCard(Member.Shiki);

[CustomID("LEAVE_ANY_BATTLEFIELD_TO_ME_HBRGO_SAKI")]
public sealed class GardenChiroru() : GardenCard(Member.Chiroru);

[CustomID("LEGACY_FLASH_HBRGO_SAKI")]
public sealed class GardenInori() : GardenCard(Member.Inori);

[CustomID("FOLLOW_BEHIND_ME_HBRGO_SAKI")]
public sealed class GardenMaki() : GardenCard(Member.Maki);

[CustomID("READY_STEADY_DIE_HBRGO_SAKI")]
public sealed class GardenCarol() : GardenCard(Member.Carol);

[CustomID("THERE_IS_ONLY_ONE_TRUTH_HBRGO_SAKI")]
public sealed class GardenIrene() : GardenCard(Member.Irene);

[CustomID("REPENTANCE_TIME_HBRGO_SAKI")]
public sealed class GardenMaria() : GardenCard(Member.Maria);

[CustomID("NUMBERS_ARE_THE_SOURCE_HBRGO_SAKI")]
public sealed class GardenVritika() : GardenCard(Member.Vritika);

[CustomID("WITNESS_MY_SUPREMACY_HBRGO_SAKI")]
public sealed class GardenYingxia() : GardenCard(Member.Yingxia);

[CustomID("LOVE_CHARLOTTA_HBRGO_SAKI")]
public sealed class GardenCharlotta() : GardenCard(Member.Charlotta);

[CustomID("BOOST_UP_HBRGO_SAKI")]
public sealed class GardenNanami() : GardenCard(Member.Nanami);
