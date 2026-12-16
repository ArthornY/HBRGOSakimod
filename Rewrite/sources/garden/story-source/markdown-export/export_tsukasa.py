import sys
from pathlib import Path
sys.path.insert(0, r'D:\stsmod\.ai-collab\handoffs\garden-recall-story-20261116\tools')
import build_tsukasa_preview as b
def fmt(spec):
    kind, speaker, text, bg, chars = spec
    who = {'narration': '旁白', 'thought': '心声'}.get(kind, speaker)
    return f'{who}：{text}'
out = ['# 东城司：相遇页和七段回忆（初稿，已放进剧情工坊预览）', '',
       '- 用户原话「做吧」（同意了 `tsukasa-outline.md` 的排法）。',
       '- 格式：「旁白：」是旁白；「心声：」是丰川祥子的心声；其余是台词，冒号前是说话人。',
       '- 预览：剧情工坊「我的剧情」里的「东城司 · 相遇页和回忆预览（31A）」（`RECALL_TSUKASA_PREVIEW`）。文字和这份同源，由 `tools\\build_tsukasa_preview.py` 生成。',
       '', '## 相遇页（录音室，选「东城司」后）', '']
out += [fmt(s) for s in b.ENCOUNTER]
out += ['', '奖励照录音室事件现有的：疯狂＋8，从3张卡牌中选择1张获得。']
for pid, title, lines in b.SEGMENTS:
    out += ['', f'## {title}', ''] + [fmt(s) for s in lines]
out += ['', '## 出处对照', '',
        '- 相遇页：原作里司是 31A 乐队的键盘手、出和弦（统筹共享笔记 `31a-story-research-20261114.md`）；「要是旁边有人夸她一句」对应安科里她说祥子「完全不吝啬于夸奖他人」（#0026）。',
        '- 第 1 段：安科 #0022，浅见的问答课，第七组；「该我出场了呢」「毕竟，我可是情报员啊」「看似无理，其实处处有迹可循」「加油（小声）」「一直相信着我」；答鬼杀、Strong Zero、朝日、三得利都错。',
        '- 第 2 段：安科 #0024，午饭；「能相信的人，从来都不止有自己」「我会牢记于心的」「也许以后……要拜托你帮忙」。',
        '- 第 3 段：安科 #0026，图书馆；「完全就是情报员会说的台词……好不甘心」、妈妈是炽天使研究所所长、不让看遗体、项链、「我会帮忙的」、共犯、「丢下同伴偷吃午饭的共犯」。',
        '- 第 4 段：安科 #0033，澡堂；让爱音也当共犯、被误会成签契约、弹额头；神盾之塔、抱紧手臂、水面下握手、「妈妈工作的地方」。',
        '- 第 5 段：安科 #0081，2 月 14 日同一天生日；由希「相同之处其实还蛮多的」；生日礼物多是巧克力。',
        '- 第 6 段：安科 #0107（「祥子与司的记忆」）；「很亲切的感觉」「那抹蓝色的身影」「祥子、姐姐」「微妙地有点喜欢」；惠捶床垫那句。',
        '- 第 7 段：口令「真相未必只有一个！」照安科的译法（#0041），原作 MC01_01_06_01:426「わたしは『真実は一つと限らない』ね…。」（配音 `VC_MC01_01_06_01_Novel_00136_TTojo`，是平静的自言自语）。',
        '', '## 和大纲不一样的地方', '',
        '- 第 6 段结尾想起名字「司」，第 7 段想起全名「东城司」：第 6 段里祥子脱口叫了一声「司」，不先让她想起这个名字会对不上。',
        '- 第 4 段澡堂不放立绘：原作立绘是制服，泡澡时放上去不对。']
Path(r'D:\stsmod\.ai-collab\handoffs\garden-recall-story-20261116\31a\tsukasa-recall-draft.md').write_text('\n'.join(out) + '\n', encoding='utf-8')
print('lines', len(out))
