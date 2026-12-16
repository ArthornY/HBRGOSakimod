# How the original story scripts pose one ADV character (read-only).
# Finds the variables bound to the character (Adv.character/characterAsync("<Name>")) in every decoded
# script, then tallies Adv.actEnum/actEnum0 calls on them by face and pose.
# Usage: python -I pose_stats.py NAME [FACE ...]        e.g. TTojo Bravado Superiority
#        python -I pose_stats.py NAME --line SCRIPT LINE  -> last actEnum on NAME at or before that line
import re, sys
from collections import Counter, defaultdict
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
ROOT = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted\story\decoded')
name = sys.argv[1]
BIND = re.compile(r'(?:local\s+)?(\w+)\s*=\s*Adv\.(?:character|characterAsync|characterWithBody\w*)\(\s*"' + re.escape(name) + r'(?:Default)?"')
ACT = re.compile(r'Adv\.actEnum0?\(\s*(\w+)\s*,\s*AdvCharacterFace\.(\w+)\s*,\s*AdvCharacterEyes\.(\w+)\s*,\s*AdvCharacterMouth\.(\w+)\s*,\s*AdvCharacterPose\.(\w+)')

if '--line' in sys.argv:
    script, line_no = sys.argv[sys.argv.index('--line') + 1], int(sys.argv[sys.argv.index('--line') + 2])
    path = next(ROOT.rglob(script + '.lua'))
    lines = path.read_text(encoding='utf-8', errors='replace').splitlines()
    text = '\n'.join(lines[:line_no])
    vars_ = set(BIND.findall(text))
    last = [m for m in ACT.finditer(text) if m.group(1) in vars_]
    print('bound vars', vars_)
    for m in last[-3:]:
        print('  ', m.group(0))
    raise SystemExit(0)

faces = set(sys.argv[2:])
by_face = defaultdict(Counter)
total = Counter()
for path in ROOT.rglob('*.lua'):
    text = path.read_text(encoding='utf-8', errors='replace')
    vars_ = set(BIND.findall(text))
    if not vars_:
        continue
    for m in ACT.finditer(text):
        if m.group(1) in vars_:
            face, eyes, mouth, pose = m.group(2), m.group(3), m.group(4), m.group(5)
            total[pose] += 1
            by_face[face][pose] += 1
print('poses overall:', dict(total.most_common()))
for face, counts in sorted(by_face.items(), key=lambda kv: -sum(kv[1].values())):
    if faces and face not in faces:
        continue
    print(f'  {face:18s} {sum(counts.values()):5d}  ' + ', '.join(f'{p}:{n}' for p, n in counts.most_common()))
