# List the poses, faces, eyes and mouths an HBR ADV character offers (read-only).
# Usage: python -I list_adv_faces.py RKayamoriDefault [YIzumiDefault ...]
import sys
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / 'tools'))
from render_adv_character import Character, pointer  # noqa: E402

for name in sys.argv[1:]:
    ch = Character(EDITOR / 'extracted', name)
    paths = sorted({ch.hierarchy(pointer(ch.tree(k)['m_GameObject']))
                    for k, o in ch.objects.items() if o.type.name == 'MeshFilter'})
    root = ch.root_path + '/Mesh/'
    poses, faces = set(), {}
    for p in paths:
        if not p.startswith(root):
            continue
        parts = p[len(root):].split('/')
        if parts[0] == 'Body' and len(parts) > 1:
            poses.add(parts[1])
        elif parts[0] == 'Face' and len(parts) >= 5:
            pose, face, kind, leaf = parts[1], parts[2], parts[3], parts[4]
            faces.setdefault((pose, face), {}).setdefault(kind, set()).add(leaf)
    print('==', name, 'presets:', ', '.join(ch.presets))
    print('poses:', ', '.join(sorted(poses)))
    for (pose, face), kinds in sorted(faces.items()):
        print(f'  {pose}/{face}: ' + '; '.join(f'{k}=' + ','.join(sorted(v)) for k, v in sorted(kinds.items())))
