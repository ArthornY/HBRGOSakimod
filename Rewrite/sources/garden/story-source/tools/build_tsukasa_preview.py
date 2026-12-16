# Build the 东城司 encounter page + seven recall segments as a story-studio preview (standalone workspace).
# Usage: python -I build_tsukasa_preview.py [--qa QA_DIR]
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
CHARS = OUT / 'chars' / 'tsukasa'
SUB = 'recall_tsukasa'
RES = f'res://images/story/{SUB}/'
EVENT_ID = 'RECALL_TSUKASA_PREVIEW'

# ---------- expression variants (差分) ----------
# 司 has her arms on a separate BodyFront layer; adv_full.FullCharacter draws it.
# Poses follow the original scripts' habit for each face (tools/pose_stats.py TTojo):
#   Neutral/Serious2/LittleJoy/TightSmile -> Pose_01 (hand on hip); Joy/Sadness -> Pose_02 (hands together);
#   Thought/Surprise/Superiority -> Pose_03 (hand at the mouth); the seraph-code line MC01_01_06_01:426 -> Pose_01.
# Upset2 and Serious3 have no original data: Pose_04 (hand in her hair) for flustered / pained moments.
# At the keyboard she uses Pose_02, hands low in front, as if on the keys.
VARIANTS = {
    's_neutral':     ('TTojoDefault', 'Pose_01', 'Neutral', 'EyeOpen', 'Mouth_01'),
    's_keys':        ('TTojoDefault', 'Pose_02', 'Thought', 'EyeOpen', 'Mouth_01'),
    's_keys_upset':  ('TTojoDefault', 'Pose_02', 'Upset2', 'EyeOpen', 'Mouth_01'),
    's_thought':     ('TTojoDefault', 'Pose_03', 'Thought', 'EyeOpen', 'Mouth_01'),
    's_superiority': ('TTojoDefault', 'Pose_03', 'Superiority', 'EyeClose', 'Mouth_01'),
    's_bravado':     ('TTojoDefault', 'Pose_01', 'Bravado', 'EyeClose', 'Mouth_01'),
    's_serious':     ('TTojoDefault', 'Pose_01', 'Serious2', 'EyeOpen', 'Mouth_01'),
    's_surprise':    ('TTojoDefault', 'Pose_03', 'Surprise', 'EyeOpen', 'Mouth_01'),
    's_upset':       ('TTojoDefault', 'Pose_04', 'Upset2', 'EyeOpen', 'Mouth_01'),
    's_littlejoy':   ('TTojoDefault', 'Pose_01', 'LittleJoy', 'EyeOpen', 'Mouth_01'),
    's_tight':       ('TTojoDefault', 'Pose_01', 'TightSmile', 'EyeOpen', 'Mouth_01'),
    's_joy':         ('TTojoDefault', 'Pose_02', 'Joy', 'EyeOpen', 'Mouth_01'),
    's_sad':         ('TTojoDefault', 'Pose_02', 'Sadness2', 'EyeOpen', 'Mouth_01'),
    's_sadclosed':   ('TTojoDefault', 'Pose_02', 'Sadness', 'EyeClose', 'Mouth_01'),
    's_pained':      ('TTojoDefault', 'Pose_04', 'Serious3', 'EyeOpen', 'Mouth_01'),
    's_shy':         ('TTojoDefault', 'Pose_02', 'LittleJoy2', 'EyeOpen', 'Mouth_01'),
    's_shout':       ('TTojoDefault', 'Pose_01', 'Shout', 'EyeOpen', 'Mouth_01'),
    'm_anger':       ('MAikawaDefault', 'Pose_01', 'Anger', 'EyeOpen', 'Mouth_01'),
}
REUSED = {'y_sigh': OUT / 'chars' / 'final' / 'y_sigh.png'}  # 由希, rendered for 月歌's preview

# ---------- backgrounds ----------
LIBRARY_BG = {
    'music': 'MusicClubHouse_fixed', 'school': 'SchoolRoom_EffectOn_Noon',
    'terrace': 'Cafeteria_OpenTerrace_Noon', 'library': 'LibraryRoom_Noon',
    'bath': 'PublicBath_BambooFence', 'room_eve': '31ARoom_Evening', 'room': '31ARoom_Noon',
    'arena': 'Arena_Default', 'dream': 'DreamSpace', 'flash': 'TmpWhite',
}
BLURRED = ['music', 'school', 'terrace', 'library', 'bath', 'room_eve', 'room']
MOD_IMAGES = {
    'bg_tower': MOD / 'images' / 'story' / '94f82a588fa5f0bb389a.png',   # 塔内冰冷的墙壁 (user's vignettes)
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


def prepare_assets(target_dir):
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
    for key in BLURRED:
        dst = target_dir / f'bg_{key}_blur.png'
        if dst.exists():
            continue
        overlay = paths.get(LIBRARY_BG[key] + '_Overlay')
        if overlay:
            shutil.copyfile(overlay, dst)
        else:  # same look as the library's 200x84 blurred overlays
            im = Image.open(paths[LIBRARY_BG[key]]).convert('RGB')
            im.resize((200, 85), Image.Resampling.LANCZOS).filter(ImageFilter.GaussianBlur(2)).save(dst)
    for name, src in MOD_IMAGES.items():
        dst = target_dir / f'{name}.png'
        if not dst.exists():
            shutil.copyfile(src, dst)
    render(VARIANTS, CHARS)
    for name in VARIANTS:
        src, dst = CHARS / f'{name}.png', target_dir / f'ch_{name}.png'
        if not dst.exists() or not filecmp.cmp(src, dst, shallow=False):
            shutil.copyfile(src, dst)
    for name, src in REUSED.items():
        dst = target_dir / f'ch_{name}.png'
        if not dst.exists() or not filecmp.cmp(src, dst, shallow=False):
            shutil.copyfile(src, dst)


# ---------- staging helpers ----------
C = dict(x=830, y=1000, height=1300)
CU = dict(x=845, y=1230, height=1750)
L = dict(x=560, y=1000, height=1300)
R = dict(x=1100, y=1000, height=1300)
IDS = {'s': 'TSUKASA', 'm': 'MEGUMI', 'y': 'YUKI'}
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


GOLD = '金色长发的少女'
AGENT = '自称情报员的少女'
TOJO = '东城同学'
FULL = '东城司'
YUKI = '戴眼镜的发型很危险的少女'
MEGUMI = '粉色的关西腔少女'
ANON = '粉发少女'
TEACHER = '讲台上的教官'
SAKI = '丰川祥子'

ENCOUNTER = [
    N('推开隔音门，断断续续的琴声迎面而来。', 'music', []),
    N('键盘前坐着一位金色长发的少女。她盯着谱面，一个音、一个音地按着和弦。', None, [ch('s_keys', C, 0.85)]),
    D(GOLD, '……这里是 F，然后是 G……唔，手指不够用了。', None, [ch('s_keys_upset', C)]),
    N('她按得很认真，指法却有些笨拙。每换一次和弦，手腕都要僵硬地抬起来一下。', None, [ch('s_keys', C)]),
    T('（……这里该换指法。拇指从下面穿过去，就不用抬手了。）'),
    N('话到嘴边，你却停住了。'),
    T('（我为什么……会知道这种事？）', None, [ch('s_keys', C, FADE)]),
    N('你低头看向自己的手。指尖仿佛还记得琴键的触感——冰凉、光滑，按下去时会轻轻回弹。', None, []),
    N('少女终于磕磕绊绊地弹完一整段，长长地舒了一口气。胸前的项链跟着轻轻一晃。', None, [ch('s_littlejoy', C)]),
    D(GOLD, '完成了……！哼哼，这点程度的和弦，对我来说——', None, [ch('s_superiority', C)]),
    N('她回过头，像是想对谁炫耀，却只看见空荡荡的房间。', None, [ch('s_surprise', C)]),
    D(GOLD, '……没人在啊。', None, [ch('s_sad', C)]),
    N('她小声嘟囔着，又把手放回了琴键上。', None, [ch('s_keys', C)]),
    T('（……要是旁边有人夸她一句就好了。）'),
    N('你看着她的背影，忽然觉得这一幕有些眼熟。', None, [ch('s_keys', C, FADE)]),
    N('脑海中隐约掠过一抹粉色。似乎也有谁，总爱抱着吉他凑到你的琴边，一遍又一遍地问你「这里怎么弹」。', None, []),
    N('而你大概也曾这样叹着气，握住对方的手指，把它们一根根摆到该在的位置上。'),
    T('（……真是的。这里不是教过好几次了吗。）'),
    N('这句话自然地浮了上来，仿佛下一刻就会有人笑着说「再教一次嘛」。'),
    N('可你等了片刻，什么也没有想起来。'),
    N('你试着看清那抹粉色，脑海中却骤然传来一阵刺痛。', 'music_blur', []),
    N('再次睁眼，面前已是塔内冰冷的墙壁。', 'tower', []),
    N('琴声停了。四周安静得能听见自己的呼吸。'),
    T('（她回过头的时候……是想找谁呢。）'),
    T('（下次，我会在旁边夸你的。）'),
]

SEGMENTS = [
    ('R1', '第 1 段 · 情报员', [
        N('教室里，问答课正进行到一半。', 'school_blur', []),
        N('大屏幕上亮着一道离谱的题目——「请回答教官最喜欢的酒的牌子」。', 'school', []),
        N('轮到你们这一组了。身旁的金色长发少女胸有成竹地站了起来。', None, [ch('s_superiority', C, 0.7)]),
        D(GOLD, '真没办法。看样子，该我出场了呢。', None, [ch('s_superiority', C)]),
        D(SAKI, '诶？你已经知道答案了么？'),
        D(GOLD, '那当然。毕竟，我可是情报员啊。', None, [ch('s_bravado', CU)]),
        D(GOLD, '这个问题看似无理，其实处处有迹可循。抓住这些蛛丝马迹，正是情报员的职责。', None, [ch('s_serious', C)]),
        D(SAKI, '加油，██同学！（小声）'),
        D(GOLD, '……！是嘛……你一直在鼓励我、一直相信着我啊。', None, [ch('s_surprise', C)]),
        D(GOLD, '那我就更不能输了呢。答案是——鬼杀！', None, [ch('s_bravado', C)]),
        D(TEACHER, '才不是这么穷酸的牌子啊！？', 'flash', []),
        D(GOLD, '……那么，Strong Zero。朝日。三得利？', 'school', [ch('s_upset', C)]),
        D(TEACHER, '全、都、不、对！！', 'flash', []),
        T('（……一道题都没答对。）', 'school_blur', [ch('s_upset', C, FADE)]),
        T('（可她每说出一个答案，都那么认真。）', 'tower', []),
        T('（「情报员」……她是这样称呼自己的。）'),
    ]),
    ('R2', '第 2 段 · 能相信的人', [
        N('午饭时间。你和自称情报员的少女，坐在同一张桌子前。', 'terrace_blur', []),
        D(AGENT, '你和██前辈会做出那样的选择，一定有属于你们的内情吧。', 'terrace', [ch('s_neutral', C)]),
        D(AGENT, '能靠自己的力量，完成自己想做的事——我觉得，这是非常了不起的事情。', None, [ch('s_littlejoy', C)]),
        D(SAKI, '不光光只是「自己的力量」哦。'),
        N('粉色的身影，在脑海中一闪而过。', None, [ch('s_littlejoy', C, FADE)]),
        D(SAKI, '……能相信的人，从来都不止有自己。', None, [ch('s_surprise', C)]),
        D(AGENT, '原来如此呢。……这句话，我会牢记于心的。', None, [ch('s_littlejoy', C)]),
        D(AGENT, '也许以后……我也会有需要拜托你帮忙的事情呢。', None, [ch('s_tight', C)]),
        D(SAKI, '诶？'),
        D(AGENT, '没什么哦。', None, [ch('s_tight', CU)]),
        T('（那时候，她没有把话说完。）', 'terrace_blur', [ch('s_tight', C, FADE)]),
        T('（可后来……她真的来拜托我了。）', 'tower', []),
    ]),
    ('R3', '第 3 段 · 共犯', [
        N('图书馆。高高的书架，一直排到了天花板。', 'library_blur', []),
        D(AGENT, '居然这么近……为什么你能找到入口？', 'library', [ch('s_surprise', C)]),
        D(SAKI, '诶？电子军人手册上不是有地图么？'),
        D(AGENT, '咕，完全就是情报员会说的台词……！好不甘心！', None, [ch('s_upset', CU)]),
        N('她压低了声音，说出了来这里的真正目的。', None, [ch('s_sad', C)]),
        D(AGENT, '我的妈妈，是炽天使研究所的所长。……有一天，他们突然告诉我，她意外去世了。'),
        D(AGENT, '是什么事故都不肯说。就连遗体……都不让我去看。', None, [ch('s_sadclosed', C)]),
        N('她掏出一条项链。那是妈妈留给她的、唯一的东西。'),
        D(SAKI, '……我会帮忙的。', None, [ch('s_surprise', C)]),
        D(SAKI, '分享秘密、一起探寻真相——我们就是「共犯」。'),
        D(AGENT, '好厉害……！是一起昧着良心、丢下同伴偷吃午饭的共犯！', None, [ch('s_joy', CU)]),
        D(SAKI, '……不是那个意思！', None, [ch('s_joy', C)]),
        T('（那条项链，在灯光下闪了一下。）', 'library_blur', [ch('s_joy', C, FADE)]),
        T('（……原来那一天，我答应过她。）', 'tower', []),
    ]),
    ('R4', '第 4 段 · 神盾之塔', [
        N('热气氤氲的澡堂。你、粉色的身影，还有自称情报员的少女，泡在同一池热水里。', 'bath_blur', []),
        D(AGENT, '如果可以的话……我希望这位前辈，也成为我的「共犯」。', 'bath', []),
        D(ANON, '共犯……诶！？祥祥又跟别的女孩子签订奇怪的契约了！？'),
        N('你伸出手，轻轻弹了一下她的额头。'),
        D(ANON, '呀啊！好痛~！'),
        D(SAKI, '我根本没用力。'),
        N('话题转到了「神盾之塔」。金发少女的眉头忽然紧皱，下意识地抱紧了自己的手臂。'),
        D(AGENT, '……奇怪。明明是没听过、没见过的地方，脑海里却好像能出现画面……'),
        N('水面下，你轻轻握住了她的手。'),
        D(AGENT, '……谢谢——啊。我想起来了。那是……妈妈工作的地方！', 'flash', []),
        T('（明明不记得，却会忽然想起来。）', 'bath_blur', []),
        T('（……和现在的我，一模一样。）', 'tower', []),
    ]),
    ('R5', '第 5 段 · 2 月 14 日', [
        N('31A 的宿舍里，不知是谁先提起了生日的话题。', 'room_eve_blur', []),
        D(AGENT, '诶？不是哦，我的生日是在 2 月 14 日来着。', 'room_eve', [ch('s_neutral', C)]),
        N('——和你，是同一天。', 'flash', []),
        D(AGENT, '我和你……居然还有这样的相同之处……！', 'room_eve', [ch('s_surprise', C)]),
        D(YUKI, '我怎么感觉你们的相同之处，其实还蛮多的。', None, [ch('y_sigh', L), ch('s_surprise', R)]),
        D(AGENT, '以前收到的生日礼物，好像很多都是巧克力来着。', None, [ch('y_sigh', L), ch('s_littlejoy', R)]),
        D(YUKI, '完全就是把情人节的巧克力，也当成生日礼物送你了啊。'),
        T('（同一天出生。一样在追着想不起来的过去。）', 'room_eve_blur', [ch('y_sigh', L, FADE), ch('s_littlejoy', R, FADE)]),
        T('（……相同之处，确实很多呢。）', 'tower', []),
        T('（东城同学……我是这样叫她的。）'),
    ]),
    ('R6', '第 6 段 · 姐姐', [
        N('31A 的宿舍。你把自己想起来的一切，全都说了出来。', 'room_blur', []),
        D(TOJO, '一开始，我确实完全没有印象……只是偶尔会觉得，你给人一种很亲切的感觉。', 'room', [ch('s_thought', C)]),
        D(TOJO, '但是……模模糊糊的记忆里，好像确实有那抹蓝色的身影。', None, [ch('s_pained', C)]),
        D(MEGUMI, '什么啊……！凭什么随便摆弄别人对家人和朋友的记忆啊……！', None, [ch('m_anger', L), ch('s_pained', R)]),
        N('关西腔的少女，一拳捶在了自己的床垫上。', 'flash', []),
        D(TOJO, '……祥子、姐姐？', 'room', [ch('s_shy', CU)]),
        D(SAKI, '……司。'),
        N('话一出口，两个人都愣住了。', None, [ch('s_surprise', C)]),
        D(TOJO, '……微妙地，有点喜欢这种感觉……！', None, [ch('s_shy', C)]),
        D(SAKI, '我、我也是……！'),
        T('（也许，我们很早以前就见过。只是那段记忆，被谁拿走了。）', 'room_blur', [ch('s_shy', C, FADE)]),
        T('（司……她的名字，是司。）', 'tower', []),
    ]),
    ('R7', '第 7 段 · 真相', [
        N('碎片一块块拼了回来。', 'dream', []),
        N('一道题都没答对的问答课。', 'school_blur', []),
        N('图书馆里的那条项链。', 'library_blur', []),
        N('水面下握住的手。', 'bath_blur', []),
        N('2 月 14 日。', 'room_eve_blur', []),
        N('金色长发的少女举起电子军人手册，喊出了召唤炽天使的口令。', 'arena', [ch('s_shout', C)]),
        D(FULL, '真相未必只有一个！', 'flash', [ch('s_shout', CU)]),
        T('（……想起来了。）', 'dream', []),
        T('（31A 的情报员。自称精英，却总是答错题。）', 'tower', []),
        T('（会给大家的歌编和弦的键盘手。）'),
        T('（戴着妈妈留下的项链，和我同一天出生的——共犯。）'),
        T('（东城司。）'),
        T('（这一次，换我陪你查清真相吧。）'),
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
        'lines': [line_json(N('东城司 · 相遇页和七段回忆（预览）', 'dream', [])),
                  line_json(N('相遇页放在录音室事件里；七段是庭牌每升一级放一段，正式版不带这个目录。'))],
        'choices': [choice('MEET', '相遇页 · 录音室', '记忆碎片事件「录音室」里选「东城司」后的那一页。', 'MEET')]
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
        'id': 'MEET', 'title': '相遇页 · 录音室', 'choicePrompt': '', 'background': '',
        'lines': [line_json(s) for s in ENCOUNTER],
        'choices': [choice('REWARD', '疯狂＋8，从3张卡牌中选择1张获得。',
                           '照录音室事件现有的奖励；预览里不发奖励，接着看第 1 段。', 'R1')],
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
        'schemaVersion': 1, 'id': EVENT_ID, 'title': '东城司 · 相遇页和回忆预览（31A）', 'eventPool': 'shared',
        'conditions': {'partyCharacters': [], 'acts': [], 'oncePerRun': True, 'afterEventIds': []},
        'presentation': {'background': img('bg_dream'), 'dialogueStyle': 'original',
                         'choicePortrait': img('saki_choice'), 'thoughtPortrait': '',
                         'portraitLayout': {'x': 46, 'y': 672, 'size': 184, 'imageScale': 1, 'imageOffsetX': 0, 'imageOffsetY': 0}},
        'startPage': 'INITIAL', 'pages': pages,
    }


def main():
    target_dir = STANDALONE / 'images' / 'story' / SUB
    if '--force-render' in sys.argv:
        render(VARIANTS, CHARS, force=True)
    prepare_assets(target_dir)
    # drop variant images that are no longer used (renamed or removed variants)
    for stale in target_dir.glob('ch_s_*.png'):
        if stale.stem[3:] not in VARIANTS:
            stale.unlink()
            print('removed stale', stale.name)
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
