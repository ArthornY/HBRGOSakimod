# Render 月歌 face/mouth candidates in one pose and tile them next to a reference image.
# Usage: python -I match_pose.py REF.png OUT.png POSE FACE:EYES:MOUTH [FACE:EYES:MOUTH ...]
import sys
from pathlib import Path
from PIL import Image, ImageDraw

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / 'tools'))
from render_adv_character import Character  # noqa: E402

ref_path, out_path, pose = sys.argv[1], sys.argv[2], sys.argv[3]
ch = Character(EDITOR / 'extracted', 'RKayamoriDefault')
tiles = []
ref = Image.open(ref_path).convert('RGBA')
ref = ref.resize((round(ref.width * 600 / ref.height), 600), Image.Resampling.LANCZOS)
t = Image.new('RGB', (300, 640), (235, 235, 235)); t.paste(ref, ((300 - ref.width) // 2, 0), ref)
ImageDraw.Draw(t).text((6, 620), 'user reference', fill=(0, 0, 0)); tiles.append(t)
for spec in sys.argv[4:]:
    face, eyes, mouth = spec.split(':')
    key = 'm' + face + eyes + mouth
    ch.presets[key] = {'Pose': pose, 'Face': face, 'Eyes': eyes, 'Mouth': mouth}
    im, _ = ch.render(key, 1024, 1368, 1)
    bbox = im.getchannel('A').getbbox()
    crop = im.crop(bbox)
    crop = crop.resize((round(crop.width * 600 / crop.height), 600), Image.Resampling.LANCZOS)
    t = Image.new('RGB', (300, 640), (235, 235, 235))
    t.paste(crop, ((300 - crop.width) // 2, 0), crop)
    ImageDraw.Draw(t).text((6, 620), f'{pose} {face} {eyes} {mouth}', fill=(0, 0, 0))
    tiles.append(t)
sheet = Image.new('RGB', (len(tiles) * 304, 640), (255, 255, 255))
for i, t in enumerate(tiles):
    sheet.paste(t, (i * 304, 0))
sheet.save(out_path)
print('tiles', len(tiles))
