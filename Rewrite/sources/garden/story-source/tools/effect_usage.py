# Aggregate how often each original Adventure effect is used across all story scripts (read-only).
# Counts Adv.effect / effectAsync / showEffect / showEffectRoutine / showEffectRotationTo calls plus
# helper calls that wrap a fixed effect (showEffectLineWork, zoomShakeWithEffect -> LineWork).
# Usage: python -I effect_usage.py [MIN_COUNT]
import re, sys
from collections import Counter, defaultdict
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
ROOT = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted\story\decoded')
minimum = int(sys.argv[1]) if len(sys.argv) > 1 else 10
CALL = re.compile(r'Adv\.(effect|effectAsync|showEffect|showEffectRoutine|showEffectRotationTo)\(\s*"Adventure/([^"]+)"')
WRAP = {'showEffectLineWork': 'LineWork/LineWork', 'zoomShakeWithEffect': 'LineWork/LineWork'}
by_path, by_folder, scripts = Counter(), Counter(), defaultdict(set)
for path in ROOT.rglob('*.lua'):
    text = path.read_text(encoding='utf-8', errors='replace')
    for m in CALL.finditer(text):
        p = m.group(2)
        by_path[p] += 1
        folder = p.split('/')[0]
        by_folder[folder] += 1
        scripts[folder].add(path.stem)
    for name, p in WRAP.items():
        n = len(re.findall(r'Adv\.' + name + r'\(', text))
        if n:
            by_path[p + ' (via ' + name + ')'] += n
            by_folder['LineWork'] += n
            scripts['LineWork'].add(path.stem)
print('folders used >=', minimum)
for folder, n in by_folder.most_common():
    if n < minimum or folder == 'Still':
        continue
    variants = [f'{p.split("/", 1)[1] if "/" in p else p}:{c}' for p, c in by_path.most_common() if p.split('/')[0] == folder][:4]
    print(f'{n:5d} {len(scripts[folder]):4d}  {folder:22s} {", ".join(variants)}')
print('Still-specific effect uses:', by_folder['Still'])
