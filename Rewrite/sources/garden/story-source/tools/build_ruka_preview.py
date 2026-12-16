# Build the 茅森月歌 recall preview for the HBR story studio (standalone workspace).
# Usage: python -I build_ruka_preview.py [--qa QA_DIR]
# - copies backgrounds / renders into STANDALONE/images/story/recall_ruka/
# - writes STANDALONE/story/events/recall_ruka_preview.json (id RECALL_RUKA_PREVIEW)
# - validates with the rules of HbrStoryDefinition (schema v1)
# - optionally renders QA frames (1600x900 canvas, same geometry as preview.js)
import filecmp, json, re, shutil, sys
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EX = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted')
MOD = Path(r'D:\stsmod\HBRGOSakiMod')
STANDALONE = Path(r'D:\stsmod\HbrStoryStudio-Portable\standalone')
CHARS = Path(r'D:\stsmod\outputs\garden-recall-story-20261116\chars\final')
SUB = 'recall_ruka'
RES = f'res://images/story/{SUB}/'
EVENT_ID = 'RECALL_RUKA_PREVIEW'

# ---------- assets ----------
LIBRARY_BG = {  # key: unpacked background name
    'cafe': 'Cafeteria_Noon', 'cafe_blur': 'Cafeteria_Noon_Overlay',
    'fount': 'FlavorFountain_Noon', 'fount_blur': 'FlavorFountain_Noon_Overlay',
    'arena': 'Arena_Default', 'arena_blur': 'Arena_Default_Overlay',
    'hall': 'SchoolHallway_Noon', 'hall_blur': 'SchoolHallway_Noon_Overlay',
    'battle': 'BattleFieldCity_Noon', 'battle_blur': 'BattleFieldCity_Noon_Overlay',
    'room': '31ARoom_Noon',
    'dream': 'DreamSpace', 'flash': 'TmpWhite',
}
MOD_IMAGES = {  # key: file inside the mod (the user's own assets)
    'tower': MOD / 'images' / 'story' / '94f82a588fa5f0bb389a.png',   # 「塔内冰冷的墙壁」 used by the user's vignettes
    'saki_choice': MOD / 'images' / 'characters' / 'hbrgo_saki_normal.png',
}


def library_paths():
    found = {}
    wanted = set(LIBRARY_BG.values())
    with (EX / 'image-index.jsonl').open(encoding='utf-8') as f:
        for line in f:
            item = json.loads(line)
            ap = (item.get('asset_paths') or [''])[0]
            if item['name'] in wanted and '/Image/Background/' in ap:
                found.setdefault(item['name'], EX / item['path'])
    missing = wanted - set(found)
    if missing:
        raise SystemExit('missing backgrounds: ' + ', '.join(sorted(missing)))
    return found


def img(key):
    return RES + key + '.png'


# ---------- staging helpers ----------
C = dict(x=830, y=1000, height=1300)
CU = dict(x=845, y=1230, height=1750)
L = dict(x=560, y=1000, height=1300)
R = dict(x=1100, y=1000, height=1300)
IDS = {'r': 'RUKA', 't': 'TEZUKA', 'y': 'YUKI'}


Y_OFFSET = {'t': 80}  # 手冢's beret sits higher in her ADV frame


def ch(variant, pos, opacity=1.0):
    return {'id': IDS[variant[0]], 'image': img('ch_' + variant), 'x': pos['x'], 'y': pos['y'] + Y_OFFSET.get(variant[0], 0),
            'height': pos['height'], 'flipX': False, 'opacity': opacity}


def N(text, bg=None, chars=None):
    return ('narration', '', text, bg, chars)


def T(text, bg=None, chars=None):
    return ('thought', '丰川祥子', text, bg, chars)


def D(speaker, text, bg=None, chars=None):
    return ('dialogue', speaker, text, bg, chars)


RUKA1, RUKA2 = '金发独眼少女', '月歌同学'
YUKI = '戴眼镜的发型很危险的少女'
TEZUKA = '穿军装的紫发女性'
SAKI = '丰川祥子'
FADE = 0.45

SEGMENTS = [
    ('R1', '第 1 段 · 午饭', [
        N('桌上摆着一份豪华得过分的日料套餐——刺身、鳗鱼，31O 部队长的福利餐。', 'cafe_blur', []),
        N('你提起了那个人告白时的事。粉色的身影，慌慌张张地说着「不是那个『知道了』的喜欢」。', 'cafe', [ch('r_neutral', C, 0.7)]),
        D(RUKA1, '哇、哇啊……视力、视力被纯爱的光芒夺走了……！', 'flash', [ch('r_blinded', CU)]),
        N('坐在对面的金发少女紧紧闭上了眼睛，像是真的被什么东西闪到了一样。', 'cafe', [ch('r_blinded', C)]),
        D(RUKA1, '作为补偿，小祥的午饭就归我了！', None, [ch('r_cheeky', C)]),
        D(SAKI, '诶！？已经吃了快一半了！？'),
        N('……算了。反正一个人也吃不完这么多。', None, [ch('r_joyclosed', C)]),
        T('（那时候的我，好像一直都是一个人吃饭。）', 'cafe_blur', [ch('r_joyclosed', C, FADE)]),
        T('（在羽丘的食堂里，在深夜啃着半价便当的时候……）', 'tower', []),
        T('（——可那一天，桌子对面有人在。）'),
    ]),
    ('R2', '第 2 段 · 名台词', [
        D(RUKA1, '小祥，你一直盯着我看……难道说，是一见钟情！？', 'cafe_blur', [ch('r_joyopen', C, 0.7)]),
        D(SAKI, '「一见钟情」是初次见面时用的成语哦。我们已经不是第一次见面了。', 'cafe', [ch('r_neutral', C)]),
        D(RUKA1, '诶，原来是这个意思吗？', None, [ch('r_surprise', C)]),
        D(SAKI, '……明明不知道意思，为什么还要用呢？'),
        D(RUKA1, '因为听起来很帅气嘛，毕竟是成语。', None, [ch('r_smug', C)]),
        N('同样的对话，又绕回了原点。'),
        D(RUKA1, '小祥懂的好多！完全就是什么都知道啊！', None, [ch('r_explain', C)]),
        D(SAKI, '——我不是什么都知道，我只是知道我知道的事情而已。', None, [ch('r_surprise', C)]),
        D(RUKA1, '出现了——！名台词——！', None, [ch('r_joyopen', CU)]),
        T('（……她总是这样叫我。）', 'cafe_blur', [ch('r_joyopen', C, FADE)]),
        T('（「小祥」。明明是随口起的称呼，却一点也不让人讨厌。）', 'tower', []),
    ]),
    ('R3', '第 3 段 · 诶嘿啾咪', [
        N('去风味街的路上，你们并肩走着。', 'fount_blur', []),
        D(RUKA1, '话说回来啊，小祥，你看过那种古早的搞笑动画吗？', 'fount', [ch('r_explain', C)]),
        N('话题来得太过唐突。你还没来得及回答，脚下就是一绊——', None, [ch('r_surprise', C)]),
        D(SAKI, '呀啊！？', 'flash', []),
        N('慌乱中，你胡乱抓住了什么。回过神来，手里攥着一团不属于你的白色布料。', 'fount', [ch('r_neutral', C)]),
        N('金发少女低头看了看，又看了看你。'),
        D(RUKA1, '……诶嘿啾咪☆', None, [ch('r_tehe', CU)]),
        D(YUKI, '——这什么鬼展开啊————！？', None, [ch('y_shout', L), ch('r_tehe', R)]),
        T('（……这段，还是不要想起来比较好。）', 'fount_blur', [ch('y_shout', L, FADE), ch('r_tehe', R, FADE)]),
        T('（可是那句「诶嘿啾咪」……总觉得在别的地方也听过。）', 'tower', []),
    ]),
    ('R4', '第 4 段 · 十八点方向', [
        N('训练场上，穿军装的紫发女性正在讲解怎样在战场上报方向。', 'arena_blur', [ch('t_neutral', C, 0.7)]),
        D(TEZUKA, '丰川，请你替我向██说明一下钟点方位指向法。', 'arena', [ch('t_neutral', C)]),
        D(SAKI, '……想象一个平放的指针式时钟。我们要前进的方向，就是十二点。', None, [ch('t_neutral', L), ch('r_neutral', R)]),
        N('话音未落，金发少女已经在原地转起了圈。', None, [ch('t_neutral', L), ch('r_panic', R)]),
        D(TEZUKA, '太慢了！为什么在原地转圈！？', None, [ch('t_shout', L), ch('r_panic', R)]),
        D(RUKA1, '呃，这个我知道……十八点方向！', None, [ch('t_shout', L), ch('r_serious', R)]),
        D(TEZUKA, '钟点方位指向法里没有这个时间！应该是六点钟方向！', None, [ch('t_shout', CU)]),
        D(RUKA1, '……我要辞去队长。', None, [ch('r_dejected', C)]),
        T('（……她是部队长啊。）', 'arena_blur', [ch('r_dejected', C, FADE)]),
        T('（说起来，我也是部队长。只是 31O 的队员，只有我一个。）', 'tower', []),
        T('（被骂成那样，她也没有真的辞掉……大概是因为，身后有那么多人在等她吧。）'),
    ]),
    ('R5', '第 5 段 · 好哈哇哇哇', [
        N('走廊上，粉色的身影拉着你的手，兴冲冲地宣布——', 'hall_blur', []),
        D('粉发少女', '我和祥祥打算在基地里重开乐队活动哦！刚刚才交了申请~！', 'hall', []),
        D(RUKA1, '噢喔！？在基地里玩乐队么！？', None, [ch('r_surprise', C)]),
        D(RUKA1, '这是什么，好摇滚！好甜蜜！好哈哇哇哇！', None, [ch('r_excited', CU)]),
        N('金发少女的眼睛亮得惊人，就好像要上台的是她自己。', None, [ch('r_excited', C)]),
        T('（……对了。她也弹吉他。）', None, [ch('r_littlejoy', C)]),
        T('（她以前也有过一支乐队，后来散了。）', 'hall_blur', [ch('r_littlejoy', C, FADE)]),
        T('（同样失去过乐队，她一说起乐队，还是会露出这副样子。）', 'tower', []),
        T('（月歌同学……我是这样叫她的。）'),
    ]),
    ('R6', '第 6 段 · 梦幻泡影', [
        N('怪物的巨螯，朝着还没收招的金发少女砸了下去。', 'battle_blur', []),
        D(RUKA2, '……！', 'battle', [ch('r_surprise', C)]),
        N('你挡在了她身前——用的是你的弓。', None, [ch('r_surprise', R, 0.8)]),
        N('咔嚓。弓身从中间折断，断掉的弓弦像丝线一样，缠上了你的双臂。', 'flash', []),
        N('断成两半的弓，化作了金色与蓝色的双刃。', 'battle', [ch('r_surprise', R)]),
        D(SAKI, '月歌同学。', None, [ch('r_serious', R)]),
        D(SAKI, '——接下来，还能跟得上我么？'),
        D(RUKA2, '————当然啦！', None, [ch('r_grin', CU)]),
        N('一左一右，宛如镜像。你们用完全一致、却又完全相反的动作，使出了同一招。', None, [ch('r_serious', C)]),
        N('——梦幻泡影。', 'flash', []),
        T('（……原来是这样。）', 'battle_blur', []),
        T('（这对双刀，是从那一天开始的。）', 'tower', []),
    ]),
    ('R7', '第 7 段 · 我的传说', [
        N('碎片一块块拼了回来。', 'dream', []),
        N('被吃掉一半的午饭。绕个不停的对话。', 'cafe_blur', []),
        N('「十八点方向」。', 'arena_blur', []),
        N('亮晶晶的眼睛。', 'hall_blur', []),
        N('并肩挥下的双刀。', 'battle_blur', []),
        D(RUKA2, '不愧是小祥~简直就是我的Soulmate！', 'room', [ch('r_soulmate', C)]),
        D(YUKI, '是是是，你们这对神人搭档就这么锁死吧。尊重，祝福。', None, [ch('y_sigh', L), ch('r_soulmate', R)]),
        N('金发少女笑着举起电子军人手册，喊出了召唤炽天使的口令。', 'arena', [ch('r_code', C)]),
        D(RUKA2, '我的传说，从此开始！', 'flash', [ch('r_code', CU)]),
        T('（……想起来了。）', 'dream', []),
        T('（31A 的部队长，She is Legend 的吉他手。）', 'tower', []),
        T('（总把怪话挂在嘴边，会抢走我半份午饭的人。）'),
        T('（茅森月歌。）'),
        T('（下次见面的时候……这次换我请她吃饭吧。）'),
    ]),
]


def line_json(spec):
    kind, speaker, text, bg, chars = spec
    return {'kind': kind, 'speaker': speaker, 'text': text, 'portrait': '',
            'background': img('bg_' + bg) if bg else '', 'portraitLayout': None,
            'characters': chars}


def choice(cid, text, desc, nxt):
    return {'id': cid, 'text': text, 'description': desc, 'nextPage': nxt,
            'rewards': {'sense': '', 'senseAmount': 0, 'cardChoices': 0}}


def build_definition():
    pages = []
    menu1 = [choice(f'SEG{i}', SEGMENTS[i - 1][1], f'庭牌升到第 {i} 级时放。', SEGMENTS[i - 1][0]) for i in range(1, 6)]
    menu1.append(choice('MORE', '第 6、7 段', '查看后两段。', 'MENU_2'))
    pages.append({'id': 'INITIAL', 'title': '目录', 'choicePrompt': '', 'background': '',
                  'lines': [line_json(N('茅森月歌 · 七段回忆（预览）', 'dream', [])),
                            line_json(N('正式版里，庭牌每升一级放一段，不带选项；这里的目录和跳转只在预览里有。'))],
                  'choices': menu1, 'characters': []})
    pages.append({'id': 'MENU_2', 'title': '目录（续）', 'choicePrompt': '', 'background': '',
                  'lines': [line_json(N('选择要看的段落。', 'dream', []))],
                  'choices': [choice('SEG6', SEGMENTS[5][1], '庭牌升到第 6 级时放。', 'R6'),
                              choice('SEG7', SEGMENTS[6][1], '庭牌升到第 7 级时放。', 'R7'),
                              choice('BACK', '返回', '回到前五段。', 'INITIAL')],
                  'characters': []})
    for index, (pid, title, lines) in enumerate(SEGMENTS):
        if index + 1 < len(SEGMENTS):
            nxt = SEGMENTS[index + 1]
            choices = [choice('NEXT', '继续：' + nxt[1], '', nxt[0]), choice('MENU', '回到目录', '', 'INITIAL')]
        else:
            choices = [choice('MENU', '回到目录', '', 'INITIAL'), choice('END', '结束预览', '', 'END')]
        pages.append({'id': pid, 'title': title, 'choicePrompt': '', 'background': '',
                      'lines': [line_json(spec) for spec in lines], 'choices': choices, 'characters': []})
    pages.append({'id': 'END', 'title': '结束', 'choicePrompt': '', 'background': '',
                  'lines': [line_json(N('预览结束。', 'dream', []))], 'choices': [], 'characters': []})
    return {
        'schemaVersion': 1, 'id': EVENT_ID, 'title': '茅森月歌 · 回忆预览（31A）', 'eventPool': 'shared',
        'conditions': {'partyCharacters': [], 'acts': [], 'oncePerRun': True, 'afterEventIds': []},
        'presentation': {'background': img('bg_dream'), 'dialogueStyle': 'original',
                         'choicePortrait': img('saki_choice'), 'thoughtPortrait': '',
                         'portraitLayout': {'x': 46, 'y': 672, 'size': 184, 'imageScale': 1, 'imageOffsetX': 0, 'imageOffsetY': 0}},
        'startPage': 'INITIAL', 'pages': pages,
    }


# ---------- validation (rules from Core/Story/HbrStoryDefinition.cs) ----------
IDENT = re.compile(r'^[A-Z][A-Z0-9_]{0,79}$')


def validate(d, image_root):
    errors = []
    def need(cond, msg):
        if not cond:
            errors.append(msg)
    def image_ok(path, field, optional):
        if optional and not path:
            return
        need(isinstance(path, str) and path.startswith('res://images/') and '\\' not in path and ':' not in path[6:]
             and all(part not in ('', '.', '..') for part in path[6:].split('/')), f'{field}: bad image path {path!r}')
        need(Path(path).suffix.lower() in ('.png', '.jpg', '.jpeg', '.webp', '.svg'), f'{field}: bad extension')
        need((image_root / path[len('res://'):]).is_file(), f'{field}: file missing {path}')
    def chars_ok(chars, field, optional):
        if optional and chars is None:
            return
        need(isinstance(chars, list) and len(chars) <= 8, f'{field}: characters must be a list of <= 8')
        ids = set()
        for i, c in enumerate(chars or []):
            need(IDENT.match(c['id']) is not None and c['id'] not in ids, f'{field}[{i}].id')
            ids.add(c['id'])
            image_ok(c['image'], f'{field}[{i}].image', False)
            need(-1600 <= c['x'] <= 3200 and -900 <= c['y'] <= 1800 and 40 <= c['height'] <= 2400 and 0 <= c['opacity'] <= 1,
                 f'{field}[{i}] numbers out of range')
    need(d['schemaVersion'] == 1, 'schemaVersion')
    need(IDENT.match(d['id']) is not None, 'id')
    need(d['title'].strip() != '', 'title')
    image_ok(d['presentation']['background'], 'presentation.background', False)
    image_ok(d['presentation']['choicePortrait'], 'presentation.choicePortrait', True)
    page_ids = [p['id'] for p in d['pages']]
    need(len(page_ids) == len(set(page_ids)), 'duplicate page ids')
    need(d['startPage'] in page_ids, 'startPage missing')
    for p in d['pages']:
        need(IDENT.match(p['id']) is not None, f'page id {p["id"]}')
        need(len(p['choices']) <= 6, f'{p["id"]}: more than 6 choices')
        image_ok(p['background'], f'{p["id"]}.background', True)
        chars_ok(p['characters'], f'{p["id"]}.characters', False)
        for i, line in enumerate(p['lines']):
            need(line['kind'] in ('narration', 'thought', 'dialogue'), f'{p["id"]}[{i}].kind')
            need(line['speaker'] is not None and line['text'].strip() != '', f'{p["id"]}[{i}] empty text')
            image_ok(line['background'], f'{p["id"]}[{i}].background', True)
            chars_ok(line['characters'], f'{p["id"]}[{i}].characters', True)
        cids = [c['id'] for c in p['choices']]
        need(len(cids) == len(set(cids)), f'{p["id"]}: duplicate choice ids')
        for c in p['choices']:
            need(IDENT.match(c['id']) is not None and c['text'].strip() != '' and c['description'] is not None, f'{p["id"]}/{c["id"]}')
            need(c['nextPage'] in page_ids, f'{p["id"]}/{c["id"]} -> missing {c["nextPage"]}')
    # reachability and every page can finish
    graph = {p['id']: [c['nextPage'] for c in p['choices']] for p in d['pages']}
    seen, stack = set(), [d['startPage']]
    while stack:
        pid = stack.pop()
        if pid in seen:
            continue
        seen.add(pid)
        stack.extend(graph[pid])
    need(seen == set(page_ids), 'unreachable pages: ' + ', '.join(sorted(set(page_ids) - seen)))
    finish = {pid for pid, nxt in graph.items() if not nxt}
    changed = True
    while changed:
        changed = False
        for pid, nxt in graph.items():
            if pid not in finish and any(n in finish for n in nxt):
                finish.add(pid)
                changed = True
    need(finish == set(page_ids), 'pages that cannot reach an ending: ' + ', '.join(sorted(set(page_ids) - finish)))
    return errors


def layout_warnings(d):
    """Wrap like preview.js (_wrap: 1240 px at 44 px YaHei, 2 rows per click) and flag awkward breaks."""
    from PIL import ImageFont
    font = ImageFont.truetype(r'C:\Windows\Fonts\msyh.ttc', 44)
    closing = set('。，、！？：；）」』…—～·.,!?)')
    warnings = []
    for p in d['pages']:
        for i, line in enumerate(p['lines']):
            rows, row = [], ''
            for c in line['text']:
                if row and font.getlength(row + c) > 1240:
                    rows.append(row); row = c
                else:
                    row += c
            rows.append(row)
            if len(rows) > 2:
                warnings.append(f'{p["id"]}[{i}] needs {len(rows)} rows (more than one click)')
            for r in rows[1:]:
                if r[:1] in closing:
                    warnings.append(f'{p["id"]}[{i}] row starts with punctuation: {r[:8]!r}')
    return warnings


# ---------- QA frames (geometry copied from Web/preview.js, original dialogue style) ----------
def qa(d, image_root, out_dir, include=lambda page_id: page_id.startswith('R')):
    from PIL import Image, ImageDraw, ImageFont
    W, H = 1600, 900
    font = lambda size: ImageFont.truetype(r'C:\Windows\Fonts\msyh.ttc', size)
    cache = {}
    def load(path):
        if path not in cache:
            cache[path] = Image.open(image_root / path[len('res://'):]).convert('RGBA')
        return cache[path]
    def cover(im):
        scale = max(W / im.width, H / im.height)
        sw, sh = W / scale, H / scale
        box = ((im.width - sw) / 2, (im.height - sh) / 2, (im.width + sw) / 2, (im.height + sh) / 2)
        return im.resize((W, H), Image.Resampling.BILINEAR, box=box)
    def wrap(text, width_px, size):
        f, rows, row = font(size), [], ''
        for chr_ in text:
            if f.getlength(row + chr_) > width_px and row:
                rows.append(row); row = chr_
            else:
                row += chr_
        rows.append(row)
        return rows
    out_dir.mkdir(parents=True, exist_ok=True)
    sheets = []
    for p in d['pages']:
        if not include(p['id']):
            continue
        frames = []
        bg_path, chars = d['presentation']['background'], p['characters']
        if p['background']:
            bg_path = p['background']
        for line in p['lines']:
            if line['background']:
                bg_path = line['background']
            if line['characters'] is not None:
                chars = line['characters']
            frame = Image.new('RGBA', (W, H), (0x31, 0x29, 0x36, 255))
            frame.alpha_composite(cover(load(bg_path)))
            for c in chars:
                im = load(c['image'])
                h = c['height']; w = h * im.width / im.height
                scaled = im.resize((max(1, round(w)), max(1, round(h))), Image.Resampling.LANCZOS)
                if c['opacity'] < 1:
                    a = scaled.getchannel('A').point(lambda v: round(v * c['opacity']))
                    scaled.putalpha(a)
                layer = Image.new('RGBA', (W, H), (0, 0, 0, 0))
                layer.paste(scaled, (round(c['x'] - w / 2), round(c['y'] - h)), scaled)
                frame.alpha_composite(layer)
            box = Image.new('RGBA', (W, H), (0, 0, 0, 0))
            dr = ImageDraw.Draw(box)
            dr.rectangle((0, 625, W, H), fill=(0, 0, 0, 173))
            if line['speaker']:
                nw = min(W - 186, int(font(36).getlength(line['speaker'])) + 56)
                dr.rectangle((114, 540, 114 + nw, 614), fill=(0, 0, 0, 153))
                dr.text((143, 594), line['speaker'], font=font(36), fill='white', anchor='ls')
            for i, row in enumerate(wrap(line['text'], 1240, 44)[:2]):
                dr.text((230, 722 + i * 60), row, font=font(44), fill='white', anchor='ls')
            frame.alpha_composite(box)
            full = frame.convert('RGB')
            (out_dir / 'frames').mkdir(exist_ok=True)
            full.resize((800, 450), Image.Resampling.LANCZOS).save(out_dir / 'frames' / f'{p["id"]}_{len(frames) + 1:02d}.png')
            frames.append(full.resize((600, 338), Image.Resampling.LANCZOS))
        cols = 4
        rows = (len(frames) + cols - 1) // cols
        sheet = Image.new('RGB', (cols * 604, rows * 342), (10, 10, 10))
        for i, fr in enumerate(frames):
            sheet.paste(fr, ((i % cols) * 604, (i // cols) * 342))
        path = out_dir / f'qa_{p["id"]}.png'
        sheet.save(path)
        sheets.append(str(path))
    return sheets


def main():
    image_root = STANDALONE
    target_dir = STANDALONE / 'images' / 'story' / SUB
    target_dir.mkdir(parents=True, exist_ok=True)
    for key, name in LIBRARY_BG.items():
        pass
    paths = library_paths()
    for key, name in LIBRARY_BG.items():
        dst = target_dir / f'bg_{key}.png'
        if not dst.exists():
            shutil.copyfile(paths[name], dst)
    for key, src in MOD_IMAGES.items():
        dst = target_dir / (('bg_' if key == 'tower' else '') + key + '.png')
        if not dst.exists():
            shutil.copyfile(src, dst)
    for png in CHARS.glob('*.png'):
        dst = target_dir / f'ch_{png.stem}.png'
        if not dst.exists() or not filecmp.cmp(png, dst, shallow=False):
            shutil.copyfile(png, dst)
    definition = build_definition()
    errors = validate(definition, image_root)
    if errors:
        print('INVALID')
        for e in errors:
            print(' -', e)
        raise SystemExit(1)
    for w in layout_warnings(definition):
        print('LAYOUT', w)
    event_dir = STANDALONE / 'story' / 'events'
    event_dir.mkdir(parents=True, exist_ok=True)
    event_path = event_dir / (EVENT_ID.lower() + '.json')
    event_path.write_text(json.dumps(definition, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    lines = sum(len(p['lines']) for p in definition['pages'] if p['id'].startswith('R'))
    print('wrote', event_path, '| pages', len(definition['pages']), '| recall lines', lines)
    used = {c['image'] for p in definition['pages'] for l in p['lines'] for c in (l['characters'] or [])}
    used |= {l['background'] for p in definition['pages'] for l in p['lines'] if l['background']}
    print('images used', len(used), '| files in folder', len(list(target_dir.glob('*.png'))))
    if '--qa' in sys.argv:
        out = Path(sys.argv[sys.argv.index('--qa') + 1])
        for s in qa(definition, image_root, out):
            print('qa', s)


if __name__ == '__main__':
    main()
