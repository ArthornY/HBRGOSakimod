# Find unpacked HBR background/still images by folder or name (read-only).
# Usage:
#   python -I bg_find.py list FOLDER [FOLDER ...]          -> names in Background/<FOLDER>/
#   python -I bg_find.py sheet OUT.png NAME [NAME ...]     -> labelled thumbnail sheet of exact names
#   python -I bg_find.py path NAME [NAME ...]              -> absolute PNG paths
import json, sys
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EX = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted')
records = {}
folders = {}
with (EX / 'image-index.jsonl').open(encoding='utf-8') as f:
    for line in f:
        item = json.loads(line)
        paths = item.get('asset_paths') or ['']
        ap = paths[0]
        name = item['name']
        if '/Image/Background/' in ap or '/Image/Still/' in ap:
            records.setdefault(name, item)
            if '/Image/Background/' in ap:
                folder = ap.split('/Image/Background/')[1].split('/')[0]
                folders.setdefault(folder, set()).add(name)

mode = sys.argv[1]
if mode == 'list':
    for folder in sys.argv[2:]:
        names = sorted(n for n in folders.get(folder, ()) if not n.endswith('_Overlay'))
        print(folder, ':', ', '.join(names))
elif mode == 'path':
    for name in sys.argv[2:]:
        rec = records.get(name)
        print(name, '=>', (EX / rec['path']) if rec else 'MISSING')
elif mode == 'sheet':
    from PIL import Image, ImageDraw
    out, names = sys.argv[2], sys.argv[3:]
    tiles = []
    for name in names:
        rec = records.get(name)
        if not rec:
            print('MISSING', name)
            continue
        im = Image.open(EX / rec['path']).convert('RGB')
        im.thumbnail((560, 238))
        tile = Image.new('RGB', (560, 262), (20, 20, 20))
        tile.paste(im, (0, 0))
        ImageDraw.Draw(tile).text((6, 242), name, fill=(255, 255, 255))
        tiles.append(tile)
    cols = 3
    rows = (len(tiles) + cols - 1) // cols
    sheet = Image.new('RGB', (cols * 564, rows * 266), (0, 0, 0))
    for i, t in enumerate(tiles):
        sheet.paste(t, ((i % cols) * 564, (i // cols) * 266))
    sheet.save(out)
    print('tiles', len(tiles))
