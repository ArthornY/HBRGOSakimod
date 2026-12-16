using System.Collections.Frozen;

namespace HBRGOSakiMod.Garden;

// Numeric ordering is the stable actor order on the gallery screen.
public enum Member
{
    Taki, Rana, Tomori, Anon, Soyo, Mutsumi,
    Ruka, Yuki, Megumi, Tama, Tsukasa, Karen,
    TezukaSaki, Byakko, Erika, Ichigo, Sumomo, Kozue,
    Seika, Wakki, Yayoi, Adelheid, Miko, Seira,
    Mari, Misato, Iroha, Fubuki, Risa, Akari,
    Aina, Ichiko, Nina, Minori, Yotsuha, Isuzu,
    Mua, Yuina, Miya, Monaka, Satomi, Chie,
    Hisame, Mion, Kanata, Shiki, Chiroru, Inori,
    Maki, Carol, Irene, Maria, Vritika, Yingxia,
    Charlotta, Nanami,
}

public enum Squad { MyGo, A31, B31, C31, D31, E31, F31, X31, G30, CryChic }
public enum Aim { None, Self, Enemy, All, Random, Player, Ally }
public enum Kind { Attack, Skill, Power }

public sealed record Memory(Member Id, string Actor, string Name, string Key, int Cost, Kind Type, Aim Target,
    int Skill = 0, int Hits = 0, int Divisor = 1, string? Image = null)
{
    public string Portrait => Image ?? Key.ToLowerInvariant() + ".png";
    public int Candidates => Id == Member.Megumi ? 8 : 7;
    public int Limit => Id == Member.TezukaSaki ? 6 : 7;
    public bool BelongsTo(Squad squad) => squad switch
    {
        Squad.MyGo => Id <= Member.Soyo,
        Squad.CryChic => Id is Member.Taki or Member.Tomori or Member.Soyo or Member.Mutsumi,
        Squad.A31 => Id is >= Member.Ruka and <= Member.Karen,
        Squad.B31 => Id is >= Member.Byakko and <= Member.Seika,
        Squad.C31 => Id is >= Member.Wakki and <= Member.Mari,
        Squad.D31 => Id is >= Member.Misato and <= Member.Aina,
        Squad.E31 => Id is >= Member.Ichiko and <= Member.Mua,
        Squad.F31 => Id is >= Member.Mion and <= Member.Maki,
        Squad.X31 => Id is >= Member.Carol and <= Member.Charlotta,
        Squad.G30 => Id is >= Member.Yuina and <= Member.Hisame,
        _ => false
    };
}

public static class Gallery
{
    public static IReadOnlyList<Memory> All { get; } =
    [
        new(Member.Taki, "taki", "椎名立希", "HER_SONG_IS_MY_SCREAM_HBRGO_SAKI", 2, Kind.Attack, Aim.Enemy, 250, 1),
        new(Member.Rana, "rana", "要乐奈", "MATCHA_PARFAIT_HBRGO_SAKI", 1, Kind.Attack, Aim.Random, 100, 2),
        new(Member.Tomori, "tomori", "高松灯", "LOST_STAR_SONG_HBRGO_SAKI", 1, Kind.Power, Aim.Self),
        new(Member.Anon, "anon", "千早爱音", "ANON_AID_HBRGO_SAKI", 2, Kind.Power, Aim.Self),
        new(Member.Soyo, "soyo", "长崎素世", "SOYO_AID_HBRGO_SAKI", 2, Kind.Power, Aim.Self),
        new(Member.Mutsumi, "mutsumi", "若叶睦", "HALF_BODY_HBRGO_SAKI", -1, Kind.Power, Aim.None),
        new(Member.Ruka, "ruka", "茅森月歌", "MY_LEGEND_BEGINS_HBRGO_SAKI", 2, Kind.Attack, Aim.Enemy, 700, 2, 3),
        new(Member.Yuki, "yuki", "和泉由希", "HELLO_WORLD_HBRGO_SAKI", 1, Kind.Skill, Aim.All),
        new(Member.Megumi, "megumi", "逢川惠", "SAVIOR_GRAND_ENTRANCE_HBRGO_SAKI", 2, Kind.Power, Aim.Self),
        new(Member.Tama, "tama", "国见玉", "WORLDS_FINEST_HBRGO_SAKI", 1, Kind.Skill, Aim.Self),
        new(Member.Tsukasa, "tsukasa", "东城司", "MORE_THAN_ONE_TRUTH_HBRGO_SAKI", 1, Kind.Power, Aim.Self),
        new(Member.Karen, "karen", "朝仓可怜", "CRUSH_YOU_LIKE_A_BUG_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 150, 1),
        new(Member.TezukaSaki, "tezuka_saki", "手冢咲", "SUMMER_GRASS_DREAM_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 250, 1),
        new(Member.Byakko, "byakko", "白虎", "BYAKKO_ROAR_HBRGO_SAKI", 2, Kind.Attack, Aim.All, 400, 2, 3, Image: "memory_garden/byakko.png"),
        new(Member.Erika, "erika", "苍井绘里香", "PEACEFUL_MEMORIES_HBRGO_SAKI", 2, Kind.Power, Aim.Self, Image: "memory_garden/aoi.png"),
        new(Member.Ichigo, "ichigo", "水濑莓", "HELLFIRE_BURN_HBRGO_SAKI", 1, Kind.Attack, Aim.All, 200, 2, 3, Image: "memory_garden/ichigo.png"),
        new(Member.Sumomo, "sumomo", "水濑李", "FROZEN_MIST_MEOW_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 50, 4, Image: "memory_garden/sumomo.png"),
        new(Member.Kozue, "kozue", "柊木梢", "INNOCENT_REQUIEM_HBRGO_SAKI", 2, Kind.Skill, Aim.Self, Image: "memory_garden/kozue.png"),
        new(Member.Seika, "seika", "樋口圣华", "FRESH_DEATH_HBRGO_SAKI", 1, Kind.Skill, Aim.Player, Image: "memory_garden/seika.png"),
        new(Member.Wakki, "wakki", "山胁・冯・伊瓦尔", "WORLD_IS_MY_LABORATORY_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 50, 4, Image: "memory_garden/wakki.png"),
        new(Member.Yayoi, "yayoi", "丰后弥生", "WORLD_CONQUEST_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 200, 1, Image: "memory_garden/yayoi.png"),
        new(Member.Adelheid, "adelheid", "神崎阿迪尔海德", "ITS_NINJA_SHOWTIME_HBRGO_SAKI", 1, Kind.Attack, Aim.All, 50, 3, Image: "memory_garden/adelheid.png"),
        new(Member.Miko, "miko", "天音巫呼", "IMMORTAL_RECOLLECTION_HBRGO_SAKI", 1, Kind.Skill, Aim.Enemy, Image: "memory_garden/miko.png"),
        new(Member.Seira, "seira", "樱庭星罗", "STARS_GUIDE_YOU_HBRGO_SAKI", 1, Kind.Skill, Aim.Self, Image: "memory_garden/seira.png"),
        new(Member.Mari, "mari", "佐月麻里", "ALL_ORDERS_CONFIRMED_HBRGO_SAKI", 0, Kind.Skill, Aim.None, Image: "memory_garden/mari.png"),
        new(Member.Misato, "misato", "二阶堂三乡", "TENGEN_BRILLIANT_MOVE_HBRGO_SAKI", 1, Kind.Attack, Aim.All, 50, 3, Image: "memory_garden/misato.png"),
        new(Member.Iroha, "iroha", "石井色叶", "PAINT_THE_WORLD_MY_COLOR_HBRGO_SAKI", 1, Kind.Skill, Aim.Self, Image: "memory_garden/iroha.png"),
        new(Member.Fubuki, "fubuki", "命吹雪", "MAKE_A_CHANGE_KILL_YOURSELF_HBRGO_SAKI", 0, Kind.Attack, Aim.All, 50, 3, Image: "memory_garden/fubuki.png"),
        new(Member.Risa, "risa", "室伏理沙", "ALWAYS_KEEP_YOUR_CHIN_UP_HBRGO_SAKI", 1, Kind.Skill, Aim.Ally, Image: "memory_garden/risa.png"),
        new(Member.Akari, "akari", "伊达朱里", "ACE_PLAYER_IS_NOT_ME_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 100, 2, Image: "memory_garden/akari.png"),
        new(Member.Aina, "aina", "瑞原爱奈", "DIVE_AS_DEEP_AS_I_WANT_HBRGO_SAKI", 10, Kind.Attack, Aim.All, 152, 10, Image: "memory_garden/aina.png"),
        new(Member.Ichiko, "ichiko", "大岛一千子", "ELDEST_OSHIMA_IS_HERE_HBRGO_SAKI", 0, Kind.Skill, Aim.Self, Image: "memory_garden/ichiko.png"),
        new(Member.Nina, "nina", "大岛二以奈", "NARCISSISM_IS_FINE_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 50, 4, Image: "memory_garden/nina.png"),
        new(Member.Minori, "minori", "大岛三野里", "YOUR_COMBAT_DELIVERY_IS_HERE_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 100, 2, Image: "memory_garden/minori.png"),
        new(Member.Yotsuha, "yotsuha", "大岛四叶草", "ABSOLUTELY_NO_EFFORT_HBRGO_SAKI", -1, Kind.Skill, Aim.Self, 50, 1, Image: "memory_garden/yotsuha.png"),
        new(Member.Isuzu, "isuzu", "大岛五十铃", "OPEN_THE_LOCK_HBRGO_SAKI", 2, Kind.Attack, Aim.All, 51, 3, Image: "memory_garden/isuzu.png"),
        new(Member.Mua, "mua", "大岛六宇亚", "I_WILL_NOT_FALL_HBRGO_SAKI", 1, Kind.Power, Aim.Self, 50, 1, Image: "memory_garden/mua.png"),
        new(Member.Yuina, "yuina", "白河由依奈", "NOBLESSE_OBLIGE_HBRGO_SAKI", 3, Kind.Attack, Aim.Enemy, 855, 1, Image: "memory_garden/yuina.png"),
        new(Member.Miya, "miya", "桐生美也", "EXORCISING_STRING_RESOUND_HBRGO_SAKI", 1, Kind.Power, Aim.Self, 107, 2, Image: "memory_garden/miya.png"),
        new(Member.Monaka, "monaka", "月城最中", "WIND_FOREST_FIRE_MOUNTAIN_HBRGO_SAKI", 2, Kind.Attack, Aim.All, 232, 1, Image: "memory_garden/monaka.png"),
        new(Member.Satomi, "satomi", "藏里见", "HARVEST_BOUNTIFUL_GRAINS_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 50, 4, Image: "memory_garden/satomi.png"),
        new(Member.Chie, "chie", "菅原千惠", "CUTE_IS_INVINCIBLE_HBRGO_SAKI", 1, Kind.Skill, Aim.Self, Image: "memory_garden/chie.png"),
        new(Member.Hisame, "hisame", "小笠原绯雨", "SLASH_IF_CLOSE_HBRGO_SAKI", 1, Kind.Attack, Aim.All, 60, 2, Image: "memory_garden/hisame.png"),
        new(Member.Mion, "mion", "柳美音", "AS_THE_YOUNG_LADY_COMMANDS_HBRGO_SAKI", 1, Kind.Skill, Aim.Self, 76, 2, Image: "memory_garden/mion.png"),
        new(Member.Kanata, "kanata", "丸山奏多", "LET_ME_SHOW_YOU_CLASS_HBRGO_SAKI", 4, Kind.Attack, Aim.All, 174, 4, Image: "memory_garden/kanata.png"),
        new(Member.Shiki, "shiki", "华村诗纪", "THIS_IS_MY_STAGE_HBRGO_SAKI", 1, Kind.Skill, Aim.Ally, 100, 1, Image: "memory_garden/shiki.png"),
        new(Member.Chiroru, "chiroru", "松冈千吕瑠", "LEAVE_ANY_BATTLEFIELD_TO_ME_HBRGO_SAKI", 2, Kind.Power, Aim.Self, 36, 3, Image: "memory_garden/chiroru.png"),
        new(Member.Inori, "inori", "夏目祈", "LEGACY_FLASH_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 50, 4, Image: "memory_garden/inori.png"),
        new(Member.Maki, "maki", "黑泽真希", "FOLLOW_BEHIND_ME_HBRGO_SAKI", 2, Kind.Attack, Aim.All, 281, 1, Image: "memory_garden/maki.png"),
        new(Member.Carol, "carol", "卡罗尔·利帕", "READY_STEADY_DIE_HBRGO_SAKI", 2, Kind.Attack, Aim.Enemy, 99, 4, Image: "memory_garden/carol.png"),
        new(Member.Irene, "irene", "艾琳·雷德梅茵", "THERE_IS_ONLY_ONE_TRUTH_HBRGO_SAKI", 1, Kind.Attack, Aim.Enemy, 109, 1, Image: "memory_garden/irene.png"),
        new(Member.Maria, "maria", "玛利亚·德·安洁莉斯", "REPENTANCE_TIME_HBRGO_SAKI", 1, Kind.Power, Aim.None, 105, 2, Image: "memory_garden/maria.png"),
        new(Member.Vritika, "vritika", "芙莉缇卡·巴拉克里希兰", "NUMBERS_ARE_THE_SOURCE_HBRGO_SAKI", 1, Kind.Skill, Aim.None, 51, 3, Image: "memory_garden/vritika.png"),
        new(Member.Yingxia, "yingxia", "李映夏", "WITNESS_MY_SUPREMACY_HBRGO_SAKI", 1, Kind.Skill, Aim.Self, 47, 2, Image: "memory_garden/yingxia.png"),
        new(Member.Charlotta, "charlotta", "夏洛塔·斯科波夫斯卡娅", "LOVE_CHARLOTTA_HBRGO_SAKI", 0, Kind.Attack, Aim.Enemy, 64, 3, Image: "memory_garden/charlotta.png"),
        new(Member.Nanami, "nanami", "七濑七海", "BOOST_UP_HBRGO_SAKI", 1, Kind.Skill, Aim.Self),
    ];

    public static Memory Get(Member member) => All[(int)member];
    public static FrozenDictionary<string, Memory> ByActor { get; } = All.ToFrozenDictionary(x => x.Actor, StringComparer.Ordinal);
    public static FrozenDictionary<string, Memory> ByKey { get; } = All.ToFrozenDictionary(x => x.Key, StringComparer.Ordinal);
}
