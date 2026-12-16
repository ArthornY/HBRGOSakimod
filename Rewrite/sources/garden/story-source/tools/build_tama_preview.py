# Build the 国见玉 encounter page + seven recall segments as a story-studio preview (standalone workspace).
# Her encounter page replaces the TAMA placeholder in the user's ██广场 event
# (HBRGOSakiMod/story/events/narvy_hbrgo_saki.json), so it reuses the user's own square images.
# Usage: python -I build_tama_preview.py [--force-render] [--qa QA_DIR]
# Reuses the schema checks, layout warnings and QA renderer of build_ruka_preview.py.
import filecmp, json, shutil, sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
from build_ruka_preview import validate, layout_warnings, qa  # noqa: E402
from render_variants import render  # noqa: E402

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EX = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted')
MOD = Path(r'D:\stsmod\HBRGOSakiMod')
STANDALONE = Path(r'D:\stsmod\HbrStoryStudio-Portable\standalone')
OUT = Path(r'D:\stsmod\outputs\garden-recall-story-20261116')
CHARS = OUT / 'chars' / 'tama'
SUB = 'recall_tama'
RES = f'res://images/story/{SUB}/'
EVENT_ID = 'RECALL_TAMA_PREVIEW'

# ---------- expression variants (差分) ----------
# 玉 = TKunimiDefault. Original habit (tools/pose_stats.py TKunimi): Serious, GreatSurprise, LittleJoy, Surprise,
# Superiority, Anger -> Pose_02 (fists at the chest); Neutral, Thought -> Pose_01. Pose_04 is her salute
# (no actEnum use in the scripts; used here for the captain moments). Superiority only ships closed eyes.
# 绯雨 = HOgasawaraDefault (30G), Pose_01 as in her few original uses.
VARIANTS = {
    'q_neutral':     ('TKunimiDefault', 'Pose_01', 'Neutral', 'EyeOpen', 'Mouth_01'),
    'q_joy':         ('TKunimiDefault', 'Pose_02', 'LittleJoy', 'EyeOpen', 'Mouth_01'),
    'q_smug':        ('TKunimiDefault', 'Pose_02', 'Superiority', 'EyeClose', 'Mouth_01'),
    'q_yell':        ('TKunimiDefault', 'Pose_02', 'GreatSurprise', 'EyeOpen', 'Mouth_01'),
    'q_surprise':    ('TKunimiDefault', 'Pose_02', 'Surprise', 'EyeOpen', 'Mouth_01'),
    'q_amazed':      ('TKunimiDefault', 'Pose_01', 'Amazed', 'EyeOpen', 'Mouth_01'),
    'q_serious':     ('TKunimiDefault', 'Pose_02', 'Serious', 'EyeOpen', 'Mouth_01'),
    'q_trouble':     ('TKunimiDefault', 'Pose_02', 'Trouble', 'EyeOpen', 'Mouth_01'),
    'q_salute':      ('TKunimiDefault', 'Pose_04', 'Serious', 'EyeOpen', 'Mouth_01'),
    'q_salute_joy':  ('TKunimiDefault', 'Pose_04', 'Superiority', 'EyeClose', 'Mouth_01'),
    'h_meditate':    ('HOgasawaraDefault', 'Pose_01', 'Thought', 'EyeClose', 'Mouth_01'),
    'h_neutral':     ('HOgasawaraDefault', 'Pose_01', 'Neutral', 'EyeOpen', 'Mouth_01'),
    'h_serious':     ('HOgasawaraDefault', 'Pose_01', 'Serious', 'EyeOpen', 'Mouth_01'),
    'h_tired':       ('HOgasawaraDefault', 'Pose_01', 'Tiresome', 'EyeOpen', 'Mouth_01'),
}
REUSED = {  # rendered for earlier previews with the same full renderer
    'r_cheeky': OUT / 'chars' / 'final' / 'r_cheeky.png',     # 月歌
    'r_excited': OUT / 'chars' / 'final' / 'r_excited.png',
    'r_panic': OUT / 'chars' / 'final' / 'r_panic.png',
    'm_grin': OUT / 'chars' / 'megumi' / 'm_grin.png',        # 惠
}

# ---------- backgrounds ----------
# square_eve: the anko's master lesson is at 纳比广场, 「黄昏、树下」 (#0068); the sparring is the next dusk lesson there (#0076~0077).
# forest: #0083 is a simulated forest inside the arena (「树木和坡道」); arena: after the simulation stops, 「平和的蓝色」.
# haunted: #0094 is a dark hotel corridor and stairwell; no hotel interior exists, the haunted-house corridor is closest.
LIBRARY_BG = {
    'lobby': 'PublicBath', 'bath': 'PublicBath_BambooFence', 'square_eve': 'NarvySquare_Evening',
    'forest': 'Forest_Arena', 'arena': 'Arena_Default', 'haunted': 'AmusementPark_HauntedHouse',
    'dream': 'DreamSpace', 'flash': 'TmpWhite',
}
BLURRED = ['lobby', 'bath', 'square_eve', 'forest', 'arena', 'haunted']
MOD_IMAGES = {
    'bg_tower': MOD / 'images' / 'story' / '94f82a588fa5f0bb389a.png',   # 塔内冰冷的墙壁 (user's vignettes)
    'bg_narvy': MOD / 'images' / 'story' / 'c96da969cdec9aca63d5.png',   # the user's ██广场 (narvy event)
    'bg_narvy_blur': MOD / 'images' / 'story' / '0e7852eda2e600c2faa4.png',  # the user's pain frame in that event
    'saki_choice': MOD / 'images' / 'characters' / 'hbrgo_saki_normal.png',
}


def library_index(names):
    found = {}
    with (EX / 'image-index.jsonl').open(encoding='utf-8') as f:
        for line in f:
            item = json.loads(line)
            ap = (item.get('asset_paths') or [''])[0]
            if item['name'] in names and '/Image/Background/' in ap:
                found.setdefault(item['name'], EX / item['path'])
    return found


def img(key):
    return RES + key + '.png'


def expected_files():
    names = {f'bg_{k}.png' for k in LIBRARY_BG} | {f'bg_{k}_blur.png' for k in BLURRED}
    names |= {f'{k}.png' for k in MOD_IMAGES} | {f'ch_{k}.png' for k in list(VARIANTS) + list(REUSED)}
    return names


def prepare_assets(target_dir, force_render=False):
    target_dir.mkdir(parents=True, exist_ok=True)
    wanted = set(LIBRARY_BG.values()) | {LIBRARY_BG[k] + '_Overlay' for k in BLURRED}
    paths = library_index(wanted)
    missing = [n for n in LIBRARY_BG.values() if n not in paths]
    if missing:
        raise SystemExit('missing backgrounds: ' + ', '.join(missing))
    from PIL import Image, ImageFilter
    for key, name in LIBRARY_BG.items():
        dst = target_dir / f'bg_{key}.png'
        if not dst.exists():
            shutil.copyfile(paths[name], dst)
    def mean_rgb(path):
        return Image.open(path).convert('RGB').resize((1, 1), Image.Resampling.BOX).getpixel((0, 0))

    for key in BLURRED:
        dst = target_dir / f'bg_{key}_blur.png'
        main = paths[LIBRARY_BG[key]]
        overlay = paths.get(LIBRARY_BG[key] + '_Overlay')
        if not dst.exists() and overlay:
            shutil.copyfile(overlay, dst)
        # Some library overlays do not match their background: NarvySquare_Evening_Overlay is a noon picture.
        # Generate the blur ourselves (same look as the library's 200x84 overlays) when the colours disagree.
        if not dst.exists() or max(abs(a - b) for a, b in zip(mean_rgb(dst), mean_rgb(main))) > 12:
            im = Image.open(main).convert('RGB')
            im.resize((200, 85), Image.Resampling.LANCZOS).filter(ImageFilter.GaussianBlur(2)).save(dst)
            print('generated blur for', key)
    for name, src in MOD_IMAGES.items():
        dst = target_dir / f'{name}.png'
        if not dst.exists():
            shutil.copyfile(src, dst)
    render(VARIANTS, CHARS, force=force_render)
    sources = {name: CHARS / f'{name}.png' for name in VARIANTS}
    sources.update(REUSED)
    for name, src in sources.items():
        dst = target_dir / f'ch_{name}.png'
        if not dst.exists() or not filecmp.cmp(src, dst, shallow=False):
            shutil.copyfile(src, dst)
    keep = expected_files()
    for stale in target_dir.glob('*.png'):
        if stale.name not in keep:
            stale.unlink()
            print('removed stale', stale.name)


# ---------- staging helpers ----------
C = dict(x=830, y=1000, height=1300)
CU = dict(x=845, y=1230, height=1750)
L = dict(x=560, y=1000, height=1300)
R = dict(x=1100, y=1000, height=1300)
IDS = {'q': 'TAMA', 'h': 'HISAME', 'r': 'RUKA', 'm': 'MEGUMI'}  # catalog ids: tama, hisame (小笠原绯雨, 30G), ruka, megumi
FADE = 0.45


def ch(variant, pos, opacity=1.0):
    return {'id': IDS[variant[0]], 'image': img('ch_' + variant), 'x': pos['x'], 'y': pos['y'],
            'height': pos['height'], 'flipX': False, 'opacity': opacity}


def N(text, bg=None, chars=None):
    return ('narration', '', text, bg, chars)


def T(text, bg=None, chars=None):
    return ('thought', '丰川祥子', text, bg, chars)


def D(speaker, text, bg=None, chars=None):
    return ('dialogue', speaker, text, bg, chars)


GIRL = '戴军帽的小女孩'          # the anko's own wording: 「戴着军帽的小女孩」
KUNIMI = '国见同学'              # recalled at the end of segment 4
FULL = '国见玉'
RUKA = '金发独眼少女'
MASTER = '自称天才剑士的前辈'     # 小笠原绯雨 (30G)
MEGUMI = '粉色的关西腔少女'
VOICE = '？？？'
SAKI = '丰川祥子'

ENCOUNTER = [
    T('（……好，就让它们排好队吧。）', 'narvy', []),
    N('这个念头毫无来由地浮上心头。回过神来，你已经把那些小小的黑色生物，按个子排成了整整齐齐的一列。'),
    N('只有最小的那一只，怎么也不肯待在队尾，一次又一次地挤到最前面去。'),
    D(SAKI, '……真是的。个子最小，却总想站在最前面。'),
    N('话一出口，你愣了一下。好像很久以前，你也对谁这样念叨过。'),
    D(VOICE, '不行不行！这样的阵型，一下子就会被敌人突破的！'),
    N('一个戴着军帽的小女孩，迈着大步走了过来。', None, [ch('q_neutral', C, 0.7)]),
    D(GIRL, '舰队的阵型，讲究的是攻守兼备！最小的舰艇，就应该放在——最前面！', None, [ch('q_serious', C)]),
    N('她把那只最小的生物抱到队伍最前头，后退一步，端端正正地敬了一个礼。', None, [ch('q_salute', C)]),
    D(GIRL, '全舰听令——！向前，齐步走！', None, [ch('q_salute', CU)]),
    N('██们一动不动。最小的那一只，慢吞吞地打了个滚。', None, [ch('q_salute', C)]),
    D(GIRL, '……为、为什么不听本舰长的指挥啊！？', None, [ch('q_yell', C)]),
    N('你忍不住笑出了声。'),
    D(GIRL, '啊！祥子小姐，笑了！', None, [ch('q_amazed', C)]),
    D(GIRL, '诶嘿嘿……那就算是本舰长的作战成功了！', None, [ch('q_smug', C)]),
    D(SAKI, '……请问，你是？'),
    D(GIRL, '问得好！小女子乃是前舰长、未来的剑豪——', None, [ch('q_salute_joy', C)]),
    N('熟悉的刺痛骤然袭来。', 'narvy_blur', [ch('q_salute_joy', C, FADE)]),
    N('再次睁眼，面前只剩下塔内冰冷的墙壁。', 'tower', []),
    T('（……舰长？剑豪？她到底是哪一个呢。）'),
    T('（个子小小的，却总想站在最前面……）'),
    T('（下次见面，我想好好叫一次她的名字。）'),
]

SEGMENTS = [
    ('R1', '第 1 段 · 舰长的礼貌', [
        N('第一次实战结束的晚上，你在澡堂门口遇见了她。', 'lobby_blur', []),
        D(GIRL, '啊，祥子小姐！', 'lobby', [ch('q_joy', C, 0.7)]),
        D(SAKI, '贵安，██同学。'),
        D(GIRL, '诶嘿嘿，被喊姓氏了，好高兴……！要一起洗澡吗！', None, [ch('q_smug', C)]),
        N('热水漫过肩膀。你正想舒口气，身旁先传来一声长长的感叹。', 'bath', []),
        D(GIRL, '呼哈——爽了爽了~！呜呼——！'),
        T('（中年大叔！？）'),
        D(SAKI, '这么说来，我好像还是第一次看见你把帽子摘下来呢。'),
        D(GIRL, '我其实也不想摘的！'),
        D(GIRL, '但是不摘掉的话就没法洗头，所以还是摘了！'),
        D(GIRL, '对了！今天的战斗……祥子小姐，十分感谢！'),
        D(SAKI, '是在说支援射击么？那是我的本分，不必那么郑重地道谢哦。'),
        D(GIRL, '不不不！感谢的话，一定要好好说出来才行！'),
        D(GIRL, '这是我身为舰长的礼貌！'),
        T('（舰长……）'),
        T('（那么小的孩子，说自己是舰长。）', 'bath_blur', []),
        T('（……那时候，我没有追问下去。想着等她愿意说的时候，再慢慢听就好。）', 'tower', []),
    ]),
    ('R2', '第 2 段 · 进步的空间', [
        N('话题绕了一圈。小女孩低下头，碰了碰自己的食指。', 'bath_blur', []),
        D(GIRL, '31A 的大家，都很厉害……可是我，好像总在拖后腿。', 'bath', []),
        D(GIRL, '明明是保护大家的治疗者，却总是第一个被敌人盯上……还要大家回头来保护我。'),
        D(SAKI, '你才刚入队没多久，不用给自己太大压力。'),
        D(SAKI, '比起「做不到」，我更希望你把它当成「进步空间很大」呢。'),
        D(GIRL, '喔……！就、就跟我的身高一样吗！'),
        D(SAKI, '呃，嗯？差、差不多？'),
        N('你认真地替她出起了主意。既然她的炽天使是刀，不如干脆站到前面去，把自己练成真正的攻击手。'),
        D(SAKI, '30G 有一位很会用刀的前辈。回头，我帮你问问看吧。'),
        D(GIRL, '祥子小姐，人脉好广……！我以后一定要成为像祥子小姐一样，漂亮又帅气的美少女！'),
        D(GIRL, '——然后，再找一个像██前辈一样的女朋友，卿卿我我！'),
        T('（目的意外地相当不纯！？）'),
        N('粉色的身影在脑海中一闪而过。不知为何，脸颊热了起来。'),
        T('（她想变强。不想再让大家回头来保护她。）', 'bath_blur', []),
        T('（……原来那天，是我先推了她一把。）', 'tower', []),
    ]),
    ('R3', '第 3 段 · 拜师', [
        N('几天后的黄昏。戴军帽的小女孩一路小跑，追上了你。', 'square_eve_blur', []),
        D(GIRL, '祥子小姐！小女子有一事相求！', 'square_eve', [ch('q_salute', C)]),
        D(GIRL, '小女子不才，剑术尚且稚嫩，正需要一位师傅指导！还请祥子阁下引荐！', None, [ch('q_serious', C)]),
        D(RUKA, '就是那个跟她身高差不多的、可爱的女孩子哦。', None, [ch('r_cheeky', L), ch('q_serious', R)]),
        D(GIRL, '……「身高差不多」是不必要的形容！', None, [ch('r_cheeky', L), ch('q_yell', R)]),
        N('广场的大树下，一位白发的少女正闭目养神。她的刀，杵在身前的草地上。', None, [ch('h_meditate', C)]),
        D(MASTER, '……来了么。我能感觉到，你们那份对「剑」的追求。'),
        D(GIRL, '只要您愿意收我们为徒，要我们做什么都可以！', None, [ch('q_serious', C)]),
        D(GIRL, '不然的话……我的「超帅气·Wonderful·二律背反火花拨弦·Air Bass·强强必杀剑」该怎么办……！', None, [ch('q_trouble', C)]),
        D(MASTER, '这又是什么乱七八糟的剑法啊。', None, [ch('h_tired', C)]),
        N('结果想拜师的不止她一个。你和金发独眼少女，也一起站到了她的身边。'),
        D(MASTER, '……呼。我明白了。', None, [ch('h_serious', C)]),
        D(MASTER, '徒弟们哟，你们……做好心理准备了么？', None, [ch('h_serious', CU)]),
        T('（那天的黄昏，我们三个人，拜了同一个师傅。）', 'square_eve_blur', [ch('h_serious', C, FADE)]),
        T('（她的剑，就是在那棵树下，一点一点练出来的。）', 'tower', []),
    ]),
    ('R4', '第 4 段 · 木刀', [
        N('又一个黄昏。树下的草地上，你们三个握着木刀，排成了一排。', 'square_eve_blur', []),
        D(RUKA, '我从漫长的训练中，领悟了一个真理。', 'square_eve', [ch('r_excited', C)]),
        D(RUKA, '一开始就用最强必杀，不就好了！'),
        D(RUKA, '——看招！……啊咧？飞不起来！？', None, [ch('r_panic', C)]),
        D(GIRL, '这里就交给小女子——未来剑豪，参上！', None, [ch('q_serious', C)]),
        N('她高高跃起——然后，脸朝下摔在了草地上。'),
        D(GIRL, '咕诶！剑气……出不来！？', None, [ch('q_yell', CU)]),
        D(MASTER, '没有炽天使的话，有些实战里做得到的动作，反而会做不出来。', None, [ch('h_neutral', C)]),
        D(MASTER, '反过来说，要是不靠炽天使也能使出剑技，你们会变得非常强。'),
        N('轮到你了。你向前迈出一步，草地上扬起一片尘雾。', None, []),
        N('啪、啪、哐当——两把木刀，同时飞了出去。', 'flash', []),
        D(GIRL, '呜诶……又输了！？帽子都差点被打飞了！', 'square_eve', [ch('q_trouble', C)]),
        D(SAKI, '啊，抱歉！你没受伤吧……？'),
        D(GIRL, '没有！……祥子小姐，好厉害！', None, [ch('q_amazed', C)]),
        T('（不管摔倒还是输掉，她都马上爬起来，笑得比谁都开心。）', 'square_eve_blur', [ch('q_amazed', C, FADE)]),
        T('（国见同学……我是这样叫她的。）', 'tower', []),
        T('（被我这样叫的时候，她总是高兴得不得了。）'),
    ]),
    ('R5', '第 5 段 · 替我停下的剑', [
        N('竞技场的模拟训练。虚拟的树林里，你把一把刀插在地上，另一把收到了腰侧。', 'forest_blur', []),
        D(KUNIMI, '居合……？难道说，是那个剑术！？', 'forest', [ch('q_surprise', C)]),
        T('（那几天，心里的不安一天比一天重。总觉得……少了什么。必须快点变强才行。）', None, [ch('q_surprise', C, FADE)]),
        N('你学着师傅的样子，拔刀斩出——然后，手里的剑收不住了。', 'flash', []),
        N('看不见的剑刃风暴以你为中心爆开，树木和坡道转眼间被撕得粉碎，朝身后的同伴卷了过去。', 'forest', []),
        D(KUNIMI, '——这里交给小女子！', None, [ch('q_serious', CU)]),
        N('粉发的小女孩拔剑而出。十字形的剑气，在风暴里硬生生撕开了一道口子。', None, [ch('q_serious', C)]),
        D(KUNIMI, '我没关系的！现在，必须得让祥子小姐停下来——就像、这样！'),
        N('她冲到你的面前。剑与剑，正面撞在了一起。', 'flash', []),
        D(SAKI, '给我……停下来！！', 'forest', []),
        D(KUNIMI, '咕诶——！帽子、帽子都要飞走惹——', None, [ch('q_yell', CU)]),
        D(KUNIMI, '但是，我还不能停下来……！', None, [ch('q_serious', CU)]),
        N('剑终于停了下来。模拟中断，四周变回了一片平和的蓝色。', 'arena', []),
        N('她脚下一软。你连忙接住了她。'),
        D(SAKI, '国见同学！！'),
        D(KUNIMI, '我没事！虽然手腕有点麻，但是帽子没有掉——大家呢！', None, [ch('q_joy', C)]),
        D(SAKI, '……谢谢你。'),
        D(KUNIMI, '这是小女子应该做的！毕竟我和██小姐都答应过，会好好看着祥子小姐！', None, [ch('q_smug', C)]),
        D(MEGUMI, '今天的你也很帅啊。再接再厉，没准还能长个子呢。', None, [ch('m_grin', L), ch('q_joy', R)]),
        T('（那天，是她替我停下了那把剑。）', 'arena_blur', [ch('m_grin', L, FADE), ch('q_joy', R, FADE)]),
        T('（那个总要大家回头保护的孩子……冲到了最前面。）', 'tower', []),
    ]),
    ('R6', '第 6 段 · 名台词', [
        N('那天，你和国见同学被困在了一座漆黑的酒店里。', 'haunted_blur', []),
        D(KUNIMI, '往下看，完全看不到底……', 'haunted', [ch('q_trouble', C)]),
        D(KUNIMI, '往上看，也完全看不到顶！好可怕……！'),
        D(KUNIMI, '喂喂喂——有人在吗——有人能听到吗——！'),
        N('阴森的楼梯间里，回荡着她可爱的呼叫声。本该沉重的脚步，托她的福，也轻盈了些许。'),
        D(KUNIMI, '好厉害！祥子小姐，简直就像是什么都知道一样！', None, [ch('q_amazed', C)]),
        D(SAKI, '我不是什么都知道哦——我只知道，我知道的事情而已。'),
        D(KUNIMI, '来了！名台词——！有祥子小姐在身边，这下躺赢了呢！', None, [ch('q_joy', CU)]),
        N('你在墙上划下一道朝下的箭头，给可能路过的同伴留下记号。', None, [ch('q_joy', C)]),
        D(SAKI, '……其实，我只是在模仿别人而已啦。'),
        D(KUNIMI, '那，祥子小姐模仿的那个人……一定也是一个很厉害的人呢！', None, [ch('q_amazed', C)]),
        D(SAKI, '……嗯，是呢。以后有机会的话，就介绍她给你认识吧。'),
        D(KUNIMI, '好耶~！', None, [ch('q_joy', C)]),
        N('无线电里，忽然传来一个沙哑的声音——「把我的左手……还给我……」'),
        D(KUNIMI, '咿呀啊啊啊——！好可怕好可怕！完全就是恐怖片！！', None, [ch('q_yell', CU)]),
        D(KUNIMI, '但、但是……我说好了要保护祥子小姐的……！', None, [ch('q_serious', C)]),
        T('（我答应过，要把那个人介绍给她认识。）', 'haunted_blur', [ch('q_serious', C, FADE)]),
        T('（……可我模仿的那个人，到底是谁呢。）', 'tower', []),
    ]),
    ('R7', '第 7 段 · 天下一品', [
        N('碎片一块块拼了回来。', 'dream', []),
        N('澡堂里的那句「这是我身为舰长的礼貌」。', 'bath_blur', []),
        N('黄昏的树下，三个人一起拜师。', 'square_eve_blur', []),
        N('风暴里，迎面撞上来的那把剑。', 'forest_blur', []),
        N('漆黑的楼梯间里，那一声「好耶」。', 'haunted_blur', []),
        N('戴军帽的小女孩举起电子军人手册，喊出了召唤炽天使的口令。', 'arena', [ch('q_serious', C)]),
        D(FULL, '天下一品——！', 'flash', [ch('q_salute', CU)]),
        T('（……想起来了。）', 'dream', []),
        T('（31A 的前舰长，未来的剑豪。）', 'tower', []),
        T('（个子最小，却总想站在最前面。说好要保护我，就真的冲到了我的剑前面。）'),
        T('（她自己倒是总嫌这句口令，听起来像拉面店的名字。）'),
        T('（国见玉。）'),
        T('（答应过要介绍给你认识的那个人……等我想起来，一定带她来见你。）'),
    ]),
]


def line_json(spec):
    kind, speaker, text, bg, chars = spec
    return {'kind': kind, 'speaker': speaker, 'text': text, 'portrait': '',
            'background': img('bg_' + bg) if bg else '', 'portraitLayout': None, 'characters': chars}


def choice(cid, text, desc, nxt):
    return {'id': cid, 'text': text, 'description': desc, 'nextPage': nxt,
            'rewards': {'sense': '', 'senseAmount': 0, 'cardChoices': 0}}


def build_definition():
    seg = {pid: (title, lines) for pid, title, lines in SEGMENTS}
    pages = [{
        'id': 'INITIAL', 'title': '目录', 'choicePrompt': '', 'background': '',
        'lines': [line_json(N('国见玉 · 相遇页和七段回忆（预览）', 'dream', [])),
                  line_json(N('相遇页替换██广场事件里只写着「国见玉」的那一页。')),
                  line_json(N('七段是庭牌每升一级放一段，正式版不带这个目录。'))],
        'choices': [choice('MEET', '相遇页 · ██广场', '██广场事件里选这一项后的那一页。选项文字建议改成「让██排好队吧」。', 'MEET')]
                   + [choice(f'SEG{i}', seg[f'R{i}'][0], f'庭牌升到第 {i} 级时放。', f'R{i}') for i in range(1, 5)]
                   + [choice('MORE', '第 5～7 段', '查看后三段。', 'MENU_2')],
        'characters': []}]
    pages.append({
        'id': 'MENU_2', 'title': '目录（续）', 'choicePrompt': '', 'background': '',
        'lines': [line_json(N('选择要看的段落。', 'dream', []))],
        'choices': [choice(f'SEG{i}', seg[f'R{i}'][0], f'庭牌升到第 {i} 级时放。', f'R{i}') for i in range(5, 8)]
                   + [choice('BACK', '返回', '回到前面的目录。', 'INITIAL')],
        'characters': []})
    pages.append({
        'id': 'MEET', 'title': '相遇页 · ██广场', 'choicePrompt': '', 'background': '',
        'lines': [line_json(s) for s in ENCOUNTER],
        'choices': [choice('REWARD', '领袖魅力+8，从3张卡牌中选择1张获得。',
                           '照██广场事件现有的奖励；预览里不发奖励，接着看第 1 段。', 'R1')],
        'characters': []})
    order = [pid for pid, _, _ in SEGMENTS]
    for index, pid in enumerate(order):
        title, lines = seg[pid]
        if index + 1 < len(order):
            nxt = order[index + 1]
            choices = [choice('NEXT', '继续：' + seg[nxt][0], '', nxt), choice('MENU', '回到目录', '', 'INITIAL')]
        else:
            choices = [choice('MENU', '回到目录', '', 'INITIAL'), choice('END', '结束预览', '', 'END')]
        pages.append({'id': pid, 'title': title, 'choicePrompt': '', 'background': '',
                      'lines': [line_json(s) for s in lines], 'choices': choices, 'characters': []})
    pages.append({'id': 'END', 'title': '结束', 'choicePrompt': '', 'background': '',
                  'lines': [line_json(N('预览结束。', 'dream', []))], 'choices': [], 'characters': []})
    return {
        'schemaVersion': 1, 'id': EVENT_ID, 'title': '国见玉 · 相遇页和回忆预览（31A）', 'eventPool': 'shared',
        'conditions': {'partyCharacters': [], 'acts': [], 'oncePerRun': True, 'afterEventIds': []},
        'presentation': {'background': img('bg_dream'), 'dialogueStyle': 'original',
                         'choicePortrait': img('saki_choice'), 'thoughtPortrait': '',
                         'portraitLayout': {'x': 46, 'y': 672, 'size': 184, 'imageScale': 1, 'imageOffsetX': 0, 'imageOffsetY': 0}},
        'startPage': 'INITIAL', 'pages': pages,
    }


def main():
    target_dir = STANDALONE / 'images' / 'story' / SUB
    prepare_assets(target_dir, force_render='--force-render' in sys.argv)
    definition = build_definition()
    errors = validate(definition, STANDALONE)
    if errors:
        print('INVALID')
        for e in errors:
            print(' -', e)
        raise SystemExit(1)
    for w in layout_warnings(definition):
        print('LAYOUT', w)
    event_path = STANDALONE / 'story' / 'events' / (EVENT_ID.lower() + '.json')
    event_path.write_text(json.dumps(definition, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    used = {c['image'] for p in definition['pages'] for l in p['lines'] for c in (l['characters'] or [])}
    used |= {l['background'] for p in definition['pages'] for l in p['lines'] if l['background']}
    used |= {definition['presentation']['background'], definition['presentation']['choicePortrait']}
    files = {RES + f.name for f in target_dir.glob('*.png')}
    print('wrote', event_path, '| pages', len(definition['pages']),
          '| lines', sum(len(p['lines']) for p in definition['pages']))
    print('images used', len(used), '| files', len(files), '| unused', sorted(f.rsplit('/', 1)[1] for f in files - used))
    if '--qa' in sys.argv:
        out = Path(sys.argv[sys.argv.index('--qa') + 1])
        for s in qa(definition, STANDALONE, out, include=lambda pid: pid == 'MEET' or pid.startswith('R')):
            print('qa', s)


if __name__ == '__main__':
    main()
