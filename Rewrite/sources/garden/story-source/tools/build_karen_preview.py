# Build the 朝仓可怜／可镰 encounter page + seven recall segments as a story-studio preview (standalone workspace).
# Usage: python -I build_karen_preview.py [--force-render] [--qa QA_DIR]
# Reuses the schema checks, layout warnings and QA renderer of build_ruka_preview.py.
# User decision for segment 3 (「另一个自己」): a — write it in, never say who it is or where she went.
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
CHARS = OUT / 'chars' / 'karen'
SUB = 'recall_karen'
RES = f'res://images/story/{SUB}/'
EVENT_ID = 'RECALL_KAREN_PREVIEW'

# ---------- expression variants (差分) ----------
# 可怜 = KAsakuraDefault, 可镰 = KarenDefault (two separate original sprites; switching persona swaps the image).
# Poses follow the original scripts' habit for each face (tools/pose_stats.py KAsakura / Karen / TKunimi / YIzumi):
#   可怜 Surprise/Joy/Shy -> Pose_02, Neutral -> Pose_01; 可镰 Superiority -> Pose_03 (claws up), Anger/Neutral -> Pose_02,
#   Surprise/Amazed -> Pose_01; 玉 LittleJoy -> Pose_02; 由希 Neutral -> Pose_01, LittleAmazed -> Pose_03.
VARIANTS = {
    'k_neutral':     ('KAsakuraDefault', 'Pose_01', 'Neutral', 'EyeOpen', 'Mouth_01'),
    'k_joy':         ('KAsakuraDefault', 'Pose_02', 'Joy', 'EyeOpen', 'Mouth_01'),
    'k_shy':         ('KAsakuraDefault', 'Pose_02', 'Shy', 'EyeOpen', 'Mouth_01'),
    'k_surprise':    ('KAsakuraDefault', 'Pose_02', 'Surprise', 'EyeOpen', 'Mouth_01'),
    'k_dazed':       ('KAsakuraDefault', 'Pose_01', 'Surprise2', 'EyeOpen', 'Mouth_01'),
    'k_tired':       ('KAsakuraDefault', 'Pose_01', 'Sadness4', 'EyeClose', 'Mouth_01'),
    'k_paws':        ('KAsakuraDefault', 'Pose_03', 'Joy', 'EyeOpen', 'Mouth_01'),
    'c_superiority': ('KarenDefault', 'Pose_03', 'Superiority', 'EyeOpen', 'Mouth_01'),
    'c_anger':       ('KarenDefault', 'Pose_02', 'Anger', 'EyeOpen', 'Mouth_01'),
    'c_neutral':     ('KarenDefault', 'Pose_02', 'Neutral', 'EyeOpen', 'Mouth_01'),
    'c_serious':     ('KarenDefault', 'Pose_02', 'Serious', 'EyeOpen', 'Mouth_01'),
    'c_amazed':      ('KarenDefault', 'Pose_01', 'Amazed', 'EyeOpen', 'Mouth_01'),
    'c_surprise':    ('KarenDefault', 'Pose_01', 'Surprise', 'EyeOpen', 'Mouth_01'),
    'c_grudging':    ('KarenDefault', 'Pose_01', 'Special1', 'EyeOpen', 'Mouth_01'),
    'q_littlejoy':   ('TKunimiDefault', 'Pose_02', 'LittleJoy', 'EyeOpen', 'Mouth_01'),
    'y_neutral':     ('YIzumiDefault', 'Pose_01', 'Neutral', 'EyeOpen', 'Mouth_01'),
    'y_amazed':      ('YIzumiDefault', 'Pose_03', 'LittleAmazed', 'EyeOpen', 'Mouth_01'),
    's_serious':     ('TTojoDefault', 'Pose_01', 'Serious2', 'EyeOpen', 'Mouth_01'),
}

# ---------- backgrounds ----------
LIBRARY_BG = {
    # mall: the anko's gift contest is at 「超市门口」 on Day 6 night (#0043); the original supermarket scene
    # (MC02_04_10_02) opens on ShoppingMall_Night. Was 31ARoom_Night in the first build (wrong location).
    'gym': 'Gym_Evening', 'front': 'Gym_Front_Evening', 'cafe': 'Cafeteria_Night', 'mall': 'ShoppingMall_Night',
    'battle': 'BattleFieldCity_Noon', 'arena': 'Arena_Default', 'dream': 'DreamSpace', 'flash': 'TmpWhite',
}
BLURRED = ['gym', 'front', 'cafe', 'mall', 'battle']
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
    render(VARIANTS, CHARS, force=force_render)
    for name in VARIANTS:
        src, dst = CHARS / f'{name}.png', target_dir / f'ch_{name}.png'
        if not dst.exists() or not filecmp.cmp(src, dst, shallow=False):
            shutil.copyfile(src, dst)
    keep = {f'bg_{k}.png' for k in LIBRARY_BG} | {f'bg_{k}_blur.png' for k in BLURRED}
    keep |= {f'{k}.png' for k in MOD_IMAGES} | {f'ch_{k}.png' for k in VARIANTS}
    for stale in target_dir.glob('*.png'):
        if stale.name not in keep:
            stale.unlink()
            print('removed stale', stale.name)


# ---------- staging helpers ----------
C = dict(x=830, y=1000, height=1300)
CU = dict(x=845, y=1230, height=1750)
L = dict(x=560, y=1000, height=1300)
R = dict(x=1100, y=1000, height=1300)
IDS = {'k': 'KAREN', 'c': 'KAREN', 'q': 'TAMA', 'y': 'YUKI', 's': 'TSUKASA'}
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


GIRL = '戴猫耳兜帽的少女'
GIRL_Q = '戴猫耳兜帽的少女？'   # 可镰; the original labels her first lines 「朝倉 可憐？」
FULL_Q = '朝仓可怜？'
YUKI = '戴眼镜的发型很危险的少女'
TAMA = '戴军帽的小女孩'          # same label as in 玉's own recall story (the anko's 「戴着军帽的小女孩」)
GOLD = '金色长发的少女'
SAKI = '丰川祥子'

ENCOUNTER = [
    N('推开健身房的门，器械运转的嗡嗡声迎面而来。', 'gym', []),
    N('角落的器械前，一位戴着猫耳兜帽的少女正咬着牙，一下、一下地拉着拉力器。', None, [ch('k_tired', C, 0.85)]),
    D(GIRL, '呼……呼……我其实……不太擅长运动……', None, [ch('k_tired', C)]),
    N('她停了下来，低着头喘气。兜帽的影子落在脸上，越压越低。', None, [ch('k_tired', C, FADE)]),
    N('——再抬起头时，那双眼睛是红的。', None, [ch('c_neutral', C)]),
    D(GIRL_Q, '嘻哈哈哈哈！这家伙的体能也太差了——让开，老娘来！', None, [ch('c_superiority', C)]),
    N('她抓起哑铃，不要命似的举了起来。一下，两下，三下——', None, [ch('c_superiority', C)]),
    N('然后，手臂一软。', None, [ch('c_surprise', C)]),
    D(GIRL, '……诶？我刚刚……？手臂、好酸……', None, [ch('k_dazed', C)]),
    T('（同一个身体里，两个人轮流在使劲。）'),
    T('（……真是乱来。）'),
    N('你本该觉得奇怪才对。可看着她们，你却只觉得熟悉。', None, [ch('k_dazed', C, FADE)]),
    T('（我的心里……以前好像也没有这么安静。）', None, []),
    N('脑海中隐约掠过一抹粉色。似乎也有谁，总说要陪你一起锻炼，结果五分钟后就瘫在长椅上，耍赖要你帮她拿水。'),
    N('而你大概也曾叹着气把水递过去——顺手替她拧开了瓶盖。'),
    T('（……真是的。说好的陪我呢。）'),
    N('这句话自然地浮了上来，仿佛下一刻就会有人笑着回一句「明天一定！」'),
    N('可你等了片刻，什么也没有想起来。'),
    N('你试着看清那抹粉色，脑海中却骤然传来一阵刺痛。', 'gym_blur', []),
    N('再次睁眼，面前已是塔内冰冷的墙壁。', 'tower', []),
    N('器械的声音、喘气声、笑声，全都消失了。'),
    T('（一个人的身体里，可以住着两个人。）'),
    T('（……至少，让我想起她们的名字吧。）'),
]

SEGMENTS = [
    ('R1', '第 1 段 · 甜点', [
        N('入队第一晚的自助食堂，热闹得像是庆典。', 'cafe_blur', []),
        N('你端着盘子在长桌边坐下。身旁，一位戴着猫耳兜帽的少女，盘子里堆满了甜点。', 'cafe', [ch('k_joy', C, 0.7)]),
        D(GIRL, '哇……柔软的蛋糕和浓郁奶油的绝妙搭配……！', None, [ch('k_joy', CU)]),
        N('她小口小口地吃着，眼睛亮晶晶的。然后，她的视线落在了你的盘子上。', None, [ch('k_neutral', C)]),
        D(GIRL, '这个，是你自己摆的么？很漂亮呢。', None, [ch('k_shy', C)]),
        N('你低下头。主菜、配菜和酱汁，不知什么时候，已经被你摆得整整齐齐。'),
        D(SAKI, '诶？啊，嗯……谢谢夸奖……？'),
        T('（下意识就……）'),
        T('（连我自己都没注意到的事。）', 'cafe_blur', [ch('k_shy', C, FADE)]),
        T('（……她却注意到了。）', 'tower', []),
    ]),
    ('R2', '第 2 段 · 杀·人·魔', [
        N('黄昏。健身房门口的长椅旁，你又遇见了戴猫耳兜帽的少女。', 'front_blur', []),
        D(GIRL, '啊啦。下午好，丰川同学。', 'front', [ch('k_neutral', C)]),
        D(SAKI, '贵安。……听说 31A 要组乐队了？'),
        D(GIRL, '嗯。我们要重组 She is Legend——连██同学也答应了呢。', None, [ch('k_joy', C)]),
        D(SAKI, '你以前也组过乐队么？'),
        D(GIRL, '没有哦，这是第一次。', None, [ch('k_shy', C)]),
        N('她顿了一下。兜帽底下，传来一声很轻的笑。', None, [ch('k_shy', C, FADE)]),
        D(GIRL_Q, '——嘻哈哈哈哈！！因为很好玩，所以老娘就加入了啊！！', None, [ch('c_superiority', C)]),
        D(SAKI, '原来如此，连你也加入了呢。'),
        D(GIRL_Q, '……你这家伙的反应可真平淡啊。', None, [ch('c_neutral', C)]),
        D(GIRL_Q, '老娘可是杀人魔啊——杀·人·魔！', None, [ch('c_anger', CU)]),
        D(SAKI, '嗯。那么，你在乐队里负责什么呢？'),
        D(GIRL_Q, '……核嗓。老娘也是刚学会的。', None, [ch('c_neutral', C)]),
        D(GIRL_Q, '——不对，为什么话题拐到这里来了！？', None, [ch('c_amazed', C)]),
        T('（一个身体里，住着两个人。）', 'front_blur', [ch('c_amazed', C, FADE)]),
        T('（……而那时的我，一点也不觉得奇怪。）', 'tower', []),
    ]),
    ('R3', '第 3 段 · 两个人的秘密', [
        N('她在长椅上坐下，那双红色的眼睛盯着你看了很久。', 'front_blur', []),
        D(GIRL_Q, '……你这家伙，对双重人格的接受程度也太高了吧？', 'front', [ch('c_serious', C)]),
        D(SAKI, '嗯。因为我的心里，也有另一个自己。'),
        N('——两双眼睛，同时睁大了。', 'flash', []),
        D(GIRL_Q, '……什么！？', 'front', [ch('c_surprise', C)]),
        D(GIRL, '——诶诶诶诶诶！？', None, [ch('k_surprise', C)]),
        D(SAKI, '啊，换回来了。……惊讶的时候，原来会是两个人一起惊讶么？'),
        D(GIRL, '那个……我可以，喊丰川同学的名字么？', None, [ch('k_shy', C)]),
        D(SAKI, '当然可以。……请多指教，██同学，还有██同学。'),
        D(GIRL, '嗯！请多指教哦，祥子同学……们？', None, [ch('k_joy', CU)]),
        D(GIRL, '这件事，就是我们之间的秘密呢。', None, [ch('k_shy', C)]),
        T('（那时候，我的心里还有另一个人。）', 'front_blur', [ch('k_shy', C, FADE)]),
        T('（……现在，却安静得什么也听不见了。）', 'tower', []),
    ]),
    ('R4', '第 4 段 · 瞄准镜', [
        N('超市门口。大家比赛谁买的东西最让人吃惊，轮流拿给你看。', 'mall_blur', []),
        D(TAMA, '是带电的项圈！', 'mall', [ch('q_littlejoy', C)]),
        D(SAKI, '原来如此，是给宠物用的吧？……不过，谢谢你的心意。'),
        D(YUKI, '——好疯狂啊，这个画面。', None, [ch('q_littlejoy', L), ch('y_amazed', R)]),
        D(GIRL, '下一个是我。', None, [ch('k_neutral', C)]),
        N('她拿出来的，是一个带着镜片的黑色装置。'),
        D(GIRL, '是瞄准镜。我选了一个在 FPS 游戏里见过的型号。', None, [ch('k_neutral', C)]),
        D(GIRL, '……希望祥子同学会喜欢。', None, [ch('k_shy', C)]),
        D(SAKI, '不过，这个对弓好像没什么作用……？能装在炽天使上么？'),
        D(GIRL, '要试试看么？', None, [ch('k_paws', CU)]),
        T('（她送我的，是给射手的礼物。）', 'mall_blur', [ch('k_paws', C, FADE)]),
        T('（……后来，我有没有装上它呢。）', 'tower', []),
        T('（可怜同学……我是这样叫她的。）'),
    ]),
    ('R5', '第 5 段 · 箭', [
        N('防线上的街道，到处都是星癌体。', 'battle_blur', []),
        D(GIRL_Q, '咿呀哈——！！来多少都一样！越多越好！让老娘砍个痛快！！', 'battle', [ch('c_superiority', C)]),
        N('她挥舞着镰刀，一个人冲在了最前面。'),
        D(GOLD, '……！小心头顶！', None, [ch('s_serious', L), ch('c_superiority', R)]),
        N('几只跳虫型星癌体从楼顶一跃而下，扑向冲得太靠前的她。', None, [ch('c_surprise', C)]),
        N('你的手比思考更快。弓弦响起——'),
        N('利箭破空而出。星癌体还没落地，就被钉死在了外墙上。', 'flash', []),
        D(GIRL_Q, '……哈。', 'battle', [ch('c_grudging', C)]),
        T('（她冲在最前面的时候，我的箭在后面。）', 'battle_blur', [ch('c_grudging', C, FADE)]),
        T('（……原来，我是这样和她们并肩作战的。）', 'tower', []),
    ]),
    ('R6', '第 6 段 · 杀人美学', [
        N('继续往深处推进。高架天桥的底下，倒挂着密密麻麻的跳虫。', 'battle_blur', []),
        D(YUKI, '桥底下是我们的必经之路，把桥炸塌了会很麻烦。', 'battle', [ch('y_neutral', C)]),
        D(SAKI, '——也就是说，目标是「只解决掉星癌体」呢。', None, []),
        D(SAKI, '……前路，就让我来开辟吧。'),
        N('拨弄琴弦，奏响乐章。这一次的箭雨，每一发都瞄准了要害。'),
        N('在空中划过金色轨迹的光箭，没有一支落空。', 'flash', []),
        D(GIRL_Q, '哈，不赖嘛。', 'battle', [ch('c_grudging', C)]),
        D(GIRL_Q, '这就是你的杀人美学吗——精准而优雅，不错、不错……！', None, [ch('c_superiority', C)]),
        D(SAKI, '诶，但是，这应该算是杀星癌体美学吧……？'),
        D(YUKI, '……你不用那么认真回答她也可以的。', None, [ch('y_amazed', L), ch('c_superiority', R)]),
        T('（被一个自称杀人魔的人夸了。）', 'battle_blur', [ch('c_superiority', C, FADE)]),
        T('（……却一点也不讨厌。）', 'tower', []),
        T('（可镰……那双红眼睛的主人，叫可镰。）'),
    ]),
    ('R7', '第 7 段 · 杀戮如呼吸', [
        N('碎片一块块拼了回来。', 'dream', []),
        N('堆满甜点的盘子。', 'cafe_blur', []),
        N('黄昏的长椅，那句「杀·人·魔」，还有两个人的秘密。', 'front_blur', []),
        N('那只瞄准镜。', 'mall_blur', []),
        N('钉在墙上的箭。', 'battle_blur', []),
        N('戴猫耳兜帽的少女举起电子军人手册。兜帽的影子落下来，那双眼睛变成了红色。', 'arena', [ch('c_superiority', C)]),
        D(FULL_Q, '杀戮如呼吸——！！', 'flash', [ch('c_superiority', CU)]),
        T('（……想起来了。）', 'dream', []),
        T('（31A 的主唱。爱吃甜点，第一次组乐队，会夸我摆的盘子。）', 'tower', []),
        T('（还有负责核嗓的杀人魔。嫌弃她的体能，却会夸我的箭。）'),
        T('（朝仓可怜。还有，可镰。）'),
        T('（你们两个，要一直这样吵吵闹闹下去啊。）'),
        T('（……别像我一样，变得这么安静。）'),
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
        'lines': [line_json(N('朝仓可怜／可镰 · 相遇页和七段回忆（预览）', 'dream', [])),
                  line_json(N('相遇页放在健身房事件里；七段是庭牌每升一级放一段，正式版不带这个目录。'))],
        'choices': [choice('MEET', '相遇页 · 健身房', '记忆碎片事件「健身房」里选「朝仓可怜」后的那一页。', 'MEET')]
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
        'id': 'MEET', 'title': '相遇页 · 健身房', 'choicePrompt': '', 'background': '',
        'lines': [line_json(s) for s in ENCOUNTER],
        'choices': [choice('REWARD', '疯狂＋8，从3张卡牌中选择1张获得。',
                           '照健身房事件现有的奖励；预览里不发奖励，接着看第 1 段。', 'R1')],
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
        'schemaVersion': 1, 'id': EVENT_ID, 'title': '朝仓可怜 · 相遇页和回忆预览（31A）', 'eventPool': 'shared',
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
