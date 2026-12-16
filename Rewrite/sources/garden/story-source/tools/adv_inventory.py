# Inventory of staging commands used by the original HBR story scripts (read-only).
# Usage: python -I adv_inventory.py OUT.txt [NAMESPACE ...]
# Counts every `<Namespace>.<func>(` call across extracted/story/decoded/**/*.lua and keeps
# a few short examples per function, so the requirement can mirror the original command set.
import re, sys
from collections import Counter, defaultdict
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
ROOT = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted\story\decoded')
out = Path(sys.argv[1])
spaces = sys.argv[2:] or ['Adv', 'Sound', 'Layout', 'Effect', 'Camera', 'Screen', 'Movie', 'Voice']
CALL = re.compile(r'\b(' + '|'.join(map(re.escape, spaces)) + r')\.(\w+)\(')
counts, files, examples = Counter(), defaultdict(set), defaultdict(list)
bare = Counter()
nfiles = 0
for path in ROOT.rglob('*.lua'):
    nfiles += 1
    text = path.read_text(encoding='utf-8', errors='replace')
    for m in CALL.finditer(text):
        key = f'{m.group(1)}.{m.group(2)}'
        counts[key] += 1
        files[key].add(path.stem)
        if len(examples[key]) < 4:
            end = text.find(')', m.end())
            snippet = text[m.start(): min(len(text), (end if end > 0 else m.end()) + 1, m.start() + 160)]
            examples[key].append(f'{path.stem}: {snippet}')
    for m in re.finditer(r'(?<![\.\w])(Wait|WaitClick|WaitTouch|WaitSkip)\(', text):
        bare[m.group(1)] += 1
with out.open('w', encoding='utf-8') as f:
    f.write(f'scripts {nfiles}\n')
    for key, n in counts.most_common():
        f.write(f'\n{key}  calls={n}  scripts={len(files[key])}\n')
        for e in examples[key]:
            f.write('    ' + e.replace('\n', ' ') + '\n')
    f.write('\nbare calls: ' + ', '.join(f'{k}={v}' for k, v in bare.most_common()) + '\n')
print('scripts', nfiles, 'functions', len(counts))
for key, n in counts.most_common():
    print(f'{n:7d} {len(files[key]):5d}  {key}')
print('bare:', dict(bare))
