# Build the 逢川惠 seven recall segments as a story-studio preview (standalone workspace).
# Her garden encounter page already exists: the user's own 「教██一些杂技吧」 page in the ██广场 event
# (HBRGOSakiMod/story/events/narvy_hbrgo_saki.json, page SCENE_3), so this preview only carries the seven segments.
# Usage: python -I build_megumi_preview.py [--force-render] [--qa QA_DIR]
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
CHARS = OUT / 'chars' / 'megumi'
SUB = 'recall_megumi'
RES = f'res://images/story/{SUB}/'
EVENT_ID = 'RECALL_MEGUMI_PREVIEW'

# ---------- expression variants (差分) ----------
# 惠 = MAikawaDefault. Original habit (tools/pose_stats.py MAikawa): almost every face in Pose_01 (arms crossed);
# Anger also Pose_02 (pointing aside) and Pose_03 (pointing forward, hand on hip) -> Pose_03 for her battle cries.
# Superiority only ships closed eyes. 司 Surprise -> Pose_03 (her original habit).
VARIANTS = {
    'm_neutral':  ('MAikawaDefault', 'Pose_01', 'Neutral', 'EyeOpen', 'Mouth_01'),
    'm_smug':     ('MAikawaDefault', 'Pose_01', 'Superiority', 'EyeClose', 'Mouth_01'),
    'm_grin':     ('MAikawaDefault', 'Pose_01', 'Superiority2', 'EyeOpen', 'Mouth_01'),
    'm_yell':     ('MAikawaDefault', 'Pose_01', 'GreatSurprise', 'EyeOpen', 'Mouth_01'),
    'm_anger':    ('MAikawaDefault', 'Pose_02', 'Anger', 'EyeOpen', 'Mouth_01'),
    'm_battle':   ('MAikawaDefault', 'Pose_03', 'Anger', 'EyeOpen', 'Mouth_01'),
    'm_trouble':  ('MAikawaDefault', 'Pose_01', 'Trouble', 'EyeOpen', 'Mouth_01'),
    'm_surprise': ('MAikawaDefault', 'Pose_01', 'Surprise', 'EyeOpen', 'Mouth_01'),
    's_surprise': ('TTojoDefault', 'Pose_03', 'Surprise', 'EyeOpen', 'Mouth_01'),
}

# ---------- backgrounds ----------
# mall: the original supermarket scene (MC02_04_10_02) opens on ShoppingMall_Night; the anko's gift contest is at
#       「超市门口」 on Day 6 night. clock: the anko's bench 「钟楼附近」 in spring -> the cherry-blossom clock tower.
LIBRARY_BG = {
    'lobby': 'PublicBath', 'bath': 'PublicBath_BambooFence', 'mall': 'ShoppingMall_Night',
    'battle': 'BattleFieldCity_Noon', 'square': 'NarvySquare_Noon', 'clock': 'ClockTower_Front_CherryBlossoms_Noon',
    'arena': 'Arena_Default', 'dream': 'DreamSpace', 'flash': 'TmpWhite',
}
BLURRED = ['lobby', 'bath', 'mall', 'battle', 'square', 'clock']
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


def expected_files():
    names = {f'bg_{k}.png' for k in LIBRARY_BG} | {f'bg_{k}_blur.png' for k in BLURRED}
    names |= {f'{k}.png' for k in MOD_IMAGES} | {f'ch_{k}.png' for k in VARIANTS}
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
IDS = {'m': 'MEGUMI', 's': 'TSUKASA'}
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


PINK = '粉色的关西腔少女'      # the user's own label on her encounter page (narvy SCENE_3)
AIKAWA = '逢川同学'            # recalled at the end of segment 4
FULL = '逢川惠'
GOLD = '金色长发的少女'
SAKI = '丰川祥子'

SEGMENTS = [
    ('R1', '第 1 段 · 吐槽', [
        N('那天晚上，你在澡堂门口，遇见了一位眼熟的少女。', 'lobby_blur', []),
        D(PINK, '哦？什么啊，是你啊。', 'lobby', [ch('m_neutral', C, 0.7)]),
        N('你们理所当然地泡进了同一个浴池。', 'bath', []),
        D(PINK, '呼哈——累死了累死了。'),
        D(SAKI, '31A 今天的训练很辛苦么？'),
        D(PINK, '诶？嘛，也还好吧——话说你怎么那么自然就跟咱搭话了啊。'),
        D(SAKI, '啊，抱歉，是我失礼了。'),
        D(PINK, '行了，倒也不用那么讲礼貌，你是什么大小姐吗？咱只是习惯性吐槽而已。'),
        D(SAKI, '吐槽也能成为习惯么？不愧是关西人……！'),
        D(PINK, '这跟关西人有什么关系——虽然咱很想这么说，但好像真的有关系啊喂。'),
        T('（好流畅的吐槽……！）'),
        T('（第一眼看上去，她一点也不好相处。）', 'bath_blur', []),
        T('（……可只要一开口，就停不下来了。）', 'tower', []),
    ]),
    ('R2', '第 2 段 · 她们一定没事的', [
        N('热气氤氲的澡堂里，话题转到了乐队。粉色的关西腔少女说，她负责吉他。', 'bath_blur', []),
        D(PINK, '是很有救世主气质的乐器啊，咱还蛮喜欢的。', 'bath', []),
        D(SAKI, '也就是说……是初学者呢。'),
        D(PINK, '什么呀，看不起咱嘛！？'),
        N('脑海里，忽然响起一个得意洋洋的声音。'),
        N('「哼哼，怎么样，G 和弦！」'),
        D(SAKI, '……呵呵。只是，想起了一些以前的事情而已。'),
        D(PINK, '什么鬼，咱怎么觉得自己有一瞬间被当成代餐了？'),
        N('她又说起了乐队里的贝斯手。'),
        N('脑海里，又浮现出另一道温柔的声音。'),
        N('「啊，小祥，你也来看我们的 Live 了么？」'),
        D(PINK, '……干啥了，怎么突然露出那么失落的表情？跟吃了苦瓜似的。'),
        D(SAKI, '我只是……想起了以前的朋友。不知道现在，她们在哪里……'),
        D(PINK, '安心吧。虽然咱也不认识她们，但她们一定没事的。'),
        D(PINK, '因为咱可是救世主大人啊！你的朋友啊、想见的人啊，咱都会全力保证她们没事的。'),
        T('（她说过，会替我保证她们没事。）', 'bath_blur', []),
        T('（……可现在的我，连她们是谁都想不起来了。）', 'tower', []),
    ]),
    ('R3', '第 3 段 · 你的救世主', [
        N('热气里，你看着她的侧脸，把心里的话说了出来。', 'bath_blur', []),
        D(SAKI, '……██同学，非常可靠呢。谢谢你。', 'bath', []),
        D(PINK, '……诶、诶。干啥啦，怎么突然那么认真。'),
        D(SAKI, '我就是认真的哦。你说的话，我也会认真地、努力地去相信。'),
        D(SAKI, '希望 31A 的大家也好、我也好，都能成为你的救世主呢。'),
        D(PINK, '哈、哈？咱的……救世主？'),
        D(SAKI, '因为，一个人战斗的话会很累的哦？能相信的人，不止有自己。'),
        D(SAKI, '如果你要成为救世主、保护人类的话……那「保护你」的工作，就交给我们吧。'),
        N('她一下子站了起来，水花哗啦一声溅开。'),
        D(PINK, '……咱洗好了。'),
        D(PINK, '喂。你好像很擅长说漂亮话。不过，咱不讨厌这样的漂亮话。'),
        D(PINK, '还是谢了。那么，拜拜啦。'),
        T('（那时我说过，要保护她。）', 'bath_blur', []),
        T('（……现在，又是谁在保护她呢。）', 'tower', []),
    ]),
    ('R4', '第 4 段 · 圣诞树', [
        N('超市门口。大家比赛谁买的东西最让人吃惊，轮流拿给你看。', 'mall_blur', []),
        N('粉色的关西腔少女，直接扛出了一棵圣诞树。', 'mall', [ch('m_grin', C)]),
        D(GOLD, '……现在离圣诞节还早吧！？根本还没到冬天啊！', None, [ch('s_surprise', L), ch('m_grin', R)]),
        D(PINK, '咱也不知道为啥会卖啦，看着很有趣就买回来了。看好了啊——', None, [ch('m_smug', C)]),
        D(PINK, '——Seya！', None, [ch('m_battle', C)]),
        N('电流一闪，树上的灯饰亮了起来，绽放出五颜六色的光芒。', 'flash', []),
        D(PINK, '哼，怎么样，吓到了吧——这就是咱的超能力……', 'mall', [ch('m_grin', CU)]),
        D(SAKI, '……好厉害的圣诞树！闪闪发光的！五彩缤纷的！'),
        D(PINK, '——厉害的是树吗！？啊！？', None, [ch('m_yell', C)]),
        D(PINK, '倒是看看咱啊！？夸夸咱的超能力啊！？', None, [ch('m_anger', CU)]),
        T('（……那时候，我只顾着看树了。）', 'mall_blur', [ch('m_anger', C, FADE)]),
        T('（下次，我一定先夸你的超能力。）', 'tower', []),
        T('（逢川同学……我是这样叫她的。）'),
    ]),
    ('R5', '第 5 段 · 活靶子', [
        N('决战的街道上，巨大的星癌体张开了深渊般的嘴。', 'battle_blur', []),
        N('下一瞬间，逢川同学出现在了它的头顶。', 'battle', [ch('m_battle', C)]),
        D(AIKAWA, '救世主大人来也——！', None, [ch('m_yell', CU)]),
        N('巨剑带着惊人的气势砸下，直击星癌体的脑袋。', 'flash', []),
        N('脚下的马路，顿时龟裂开来。', 'battle', []),
        D(AIKAWA, '丰川！来打活靶子啦！', None, [ch('m_battle', C)]),
        D(SAKI, '——交给我吧。'),
        N('你瞬间来到它的身前，瞄准那张巨口，拨动了弓弦。'),
        N('先是一箭，随后是——绽放的花。', 'flash', []),
        D(AIKAWA, 'Seya！', 'battle', [ch('m_grin', C)]),
        T('（她把最好的位置，留给了我。）', 'battle_blur', [ch('m_grin', C, FADE)]),
        T('（……救世主大人，原来也会给别人搭台子啊。）', 'tower', []),
    ]),
    ('R6', '第 6 段 · 逞强', [
        N('██广场的野餐会上，一位温柔的少女，正把大家一个个当成小孩子来疼。', 'square_blur', []),
        N('她把煮鸡蛋递给逢川同学：「这是给努力的孩子的奖励哦。」', 'square', [ch('m_neutral', C)]),
        D(AIKAWA, '……不需要。', None, [ch('m_trouble', C)]),
        N('她挤出一个勉强的笑容，随便找了个借口，离开了广场。', None, [ch('m_trouble', C, FADE)]),
        T('（她别过脸的样子……像极了很久以前，拖着行李箱离开家的某个人。）', None, []),
        N('你在钟楼附近的长椅上找到了她。春天的风，轻轻拂过脸颊。', 'clock', [ch('m_trouble', C)]),
        D(AIKAWA, '咱啊……很早以前，就跟咱老妈闹掰了。'),
        D(AIKAWA, '大声说话、找人抬杠……其实全都是在逞强罢了。'),
        D(SAKI, '……这样的逢川同学，我觉得很熟悉呢。'),
        N('你学着野餐会上那位少女的样子，让她枕在你的腿上，指尖轻轻按着她的太阳穴。'),
        D(SAKI, '等到跟母亲重逢的时候，要好好道歉哦。'),
        D(AIKAWA, '……咱这样，哪还有脸面见她啊。'),
        D(SAKI, '明明你说过，要成为救世主的诶。这不是可以昂首挺胸告诉她的事情么？'),
        D(AIKAWA, '……那是「预言」啦。组织的首领说：「你是救世主，只是大家还不知道而已。」'),
        D(AIKAWA, '可咱还是忍不住，想再相信一次。……很可笑吧，咱只是个闹别扭的小屁孩而已啊。'),
        D(SAKI, '嗯。小孩子就是要闹闹别扭呢。偶尔撒撒娇，才能健康成长哦。'),
        D(AIKAWA, '……哈？', None, [ch('m_surprise', C)]),
        T('（她总说，自己是救世主。）', 'clock_blur', [ch('m_surprise', C, FADE)]),
        T('（……可那天，她只是一个想妈妈的孩子。）', 'tower', []),
    ]),
    ('R7', '第 7 段 · 救世主大人登场', [
        N('碎片一块块拼了回来。', 'dream', []),
        N('热气氤氲的澡堂，和那句「她们一定没事的」。', 'bath_blur', []),
        N('闪闪发光的圣诞树。', 'mall_blur', []),
        N('从天而降的巨剑。', 'battle_blur', []),
        N('钟楼旁的长椅，和枕在腿上的重量。', 'clock_blur', []),
        N('关西腔的少女举起电子军人手册，喊出了召唤炽天使的口令。', 'arena', [ch('m_battle', C)]),
        D(FULL, '救世主大人登场——！', 'flash', [ch('m_battle', CU)]),
        T('（……想起来了。）', 'dream', []),
        T('（31A 的大剑使。自称天才超能力者，嘴上从来不饶人。）', 'tower', []),
        T('（会替我相信朋友们平安，却总说自己不需要别人保护。）'),
        T('（逢川惠。）'),
        T('（保护你的工作……我可还没打算交给别人呢。）'),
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
        'lines': [line_json(N('逢川惠 · 七段回忆（预览）', 'dream', [])),
                  line_json(N('相遇页沿用██广场事件里现有的「教██一些杂技吧」。')),
                  line_json(N('七段是庭牌每升一级放一段，正式版不带这个目录。'))],
        'choices': [choice(f'SEG{i}', seg[f'R{i}'][0], f'庭牌升到第 {i} 级时放。', f'R{i}') for i in range(1, 5)]
                   + [choice('MORE', '第 5～7 段', '查看后三段。', 'MENU_2')],
        'characters': []}]
    pages.append({
        'id': 'MENU_2', 'title': '目录（续）', 'choicePrompt': '', 'background': '',
        'lines': [line_json(N('选择要看的段落。', 'dream', []))],
        'choices': [choice(f'SEG{i}', seg[f'R{i}'][0], f'庭牌升到第 {i} 级时放。', f'R{i}') for i in range(5, 8)]
                   + [choice('BACK', '返回', '回到前面的目录。', 'INITIAL')],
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
        'schemaVersion': 1, 'id': EVENT_ID, 'title': '逢川惠 · 回忆预览（31A）', 'eventPool': 'shared',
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
        for s in qa(definition, STANDALONE, out):
            print('qa', s)


if __name__ == '__main__':
    main()
