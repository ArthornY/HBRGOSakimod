# Contact sheet of HBR ADV expressions (read-only on the unpacked library).
# Usage: python -I adv_sheet.py OUT.png CHAR [CHAR ...]
# Renders every Pose_01 face (EyeOpen if present, else EyeClose; Mouth_01)
# plus Neutral for every other pose, crops the upper body and tiles them.
import sys
from pathlib import Path
from PIL import Image, ImageDraw

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / 'tools'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from render_adv_character import pointer  # noqa: E402
from adv_full import FullCharacter as Character  # noqa: E402  (draws BodyFront and default options)

out = Path(sys.argv[1])
W, H = 512, 684
tiles = []
for name in sys.argv[2:]:
    ch = Character(EDITOR / 'extracted', name)
    paths = {ch.hierarchy(pointer(ch.tree(k)['m_GameObject']))
             for k, o in ch.objects.items() if o.type.name == 'MeshFilter'}
    root = ch.root_path + '/Mesh/'
    faces, poses = {}, set()
    for p in paths:
        if not p.startswith(root):
            continue
        parts = p[len(root):].split('/')
        if parts[0] == 'Body' and len(parts) > 1:
            poses.add(parts[1])
        elif parts[0] == 'Face' and len(parts) >= 5 and parts[3] == 'Eye':
            faces.setdefault((parts[1], parts[2]), set()).add(parts[4])
    combos = [('Pose_01', f) for (p, f) in sorted(faces) if p == 'Pose_01']
    combos += [(p, 'Neutral') for p in sorted(poses) if p != 'Pose_01' and (p, 'Neutral') in faces]
    for pose, face in combos:
        eyes = 'EyeOpen' if 'EyeOpen' in faces[(pose, face)] else sorted(faces[(pose, face)])[0]
        key = f'{pose}_{face}'
        ch.presets[key.replace('_', '')] = {'Pose': pose, 'Face': face, 'Eyes': eyes, 'Mouth': 'Mouth_01'}
        try:
            img, _ = ch.render(key.replace('_', ''), W, H, 1)
        except Exception as exc:  # keep going; note the failure on the sheet
            img = Image.new('RGBA', (W, H), (60, 0, 0, 255))
            print('FAIL', name, key, exc)
        crop = img.crop((96, 120, 416, 560))
        tile = Image.new('RGB', (320, 470), (40, 40, 48))
        tile.paste(crop, (0, 0), crop)
        d = ImageDraw.Draw(tile)
        d.text((6, 446), f'{name[:10]} {pose[-2:]} {face}', fill=(255, 255, 255))
        tiles.append(tile)
cols = 8
rows = (len(tiles) + cols - 1) // cols
sheet = Image.new('RGB', (cols * 324, rows * 474), (20, 20, 20))
for i, t in enumerate(tiles):
    sheet.paste(t, ((i % cols) * 324, (i // cols) * 474))
sheet.save(out)
print('tiles', len(tiles), 'sheet', sheet.size)
