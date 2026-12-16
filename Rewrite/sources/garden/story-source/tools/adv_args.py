# Tally argument patterns of selected original ADV calls (read-only).
# Usage:
#   python -I adv_args.py names Adv.effect Adv.effectAsync          -> first-argument histogram
#   python -I adv_args.py args Adv.shake                            -> whole-argument-list histogram (top 25)
#   python -I adv_args.py context PATTERN [N] [BEFORE] [AFTER]      -> N scripts' call sequences around PATTERN
import re, sys
from collections import Counter
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
ROOT = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted\story\decoded')
mode = sys.argv[1]


def calls(text, name):
    for m in re.finditer(re.escape(name) + r'\(', text):
        depth, i = 1, m.end()
        while i < len(text) and depth:
            depth += {'(': 1, ')': -1}.get(text[i], 0)
            i += 1
        yield text[m.end(): i - 1]


if mode in ('names', 'args'):
    for name in sys.argv[2:]:
        hist = Counter()
        for path in ROOT.rglob('*.lua'):
            for a in calls(path.read_text(encoding='utf-8', errors='replace'), name):
                if mode == 'names':
                    hist[a.split(',')[0].strip()] += 1
                else:
                    # replace obfuscated local variable names with a placeholder
                    hist[re.sub(r'\b[A-Za-z_]\w*\b(?![\.\(\"])', lambda m: m.group(0) if m.group(0) in ('nil', 'true', 'false') or m.group(0)[0].isupper() and '.' in a else 'v', a)] += 1
        print(f'== {name}: {sum(hist.values())} calls')
        for k, n in hist.most_common(40 if mode == 'names' else 25):
            print(f'{n:6d}  {k[:120]}')
elif mode == 'context':
    pat = re.compile(sys.argv[2])
    limit = int(sys.argv[3]) if len(sys.argv) > 3 else 3
    before = int(sys.argv[4]) if len(sys.argv) > 4 else 6
    after = int(sys.argv[5]) if len(sys.argv) > 5 else 10
    shown = 0
    for path in sorted(ROOT.rglob('MC0*.lua')):
        lines = path.read_text(encoding='utf-8', errors='replace').splitlines()
        for i, line in enumerate(lines):
            if pat.search(line):
                print(f'=== {path.stem}:{i + 1}')
                for j in range(max(0, i - before), min(len(lines), i + after + 1)):
                    print(f'{j + 1:5d}: {lines[j][:200]}')
                shown += 1
                break
        if shown >= limit:
            break
