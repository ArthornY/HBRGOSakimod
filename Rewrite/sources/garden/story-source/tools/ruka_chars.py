# Render the expression variants (差分) used by the 茅森月歌 recall preview.
# Full 1024x1368 ADV frames (same camera for every variant, so swapping faces
# keeps the body in place). Reads the unpacked library only; writes OUT_DIR.
# Usage: python -I ruka_chars.py OUT_DIR [--sheet SHEET.png] [--force]
import sys
from pathlib import Path
from PIL import Image, ImageDraw

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / 'tools'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
# FullCharacter also draws BodyFront and the default option layers (月歌's hairpin), which the stock renderer skips.
from adv_full import FullCharacter as Character  # noqa: E402

VARIANTS = {
    # name: (character, pose, face, eyes, mouth)
    'r_neutral':   ('RKayamoriDefault', 'Pose_01', 'Neutral', 'EyeOpen', 'Mouth_01'),
    'r_surprise':  ('RKayamoriDefault', 'Pose_01', 'Surprise', 'EyeOpen', 'Mouth_01'),
    'r_blinded':   ('RKayamoriDefault', 'Pose_03', 'Joy', 'EyeClose', 'Mouth_03'),
    'r_cheeky':    ('RKayamoriDefault', 'Pose_01', 'Special1', 'EyeOpen', 'Mouth_01'),
    'r_joyclosed': ('RKayamoriDefault', 'Pose_01', 'Joy', 'EyeClose', 'Mouth_03'),
    'r_smug':      ('RKayamoriDefault', 'Pose_01', 'Superiority', 'EyeOpen', 'Mouth_02'),
    'r_explain':   ('RKayamoriDefault', 'Pose_04', 'Joy2', 'EyeOpen', 'Mouth_03'),
    'r_joyopen':   ('RKayamoriDefault', 'Pose_01', 'Joy2', 'EyeOpen', 'Mouth_03'),
    # 诶嘿啾咪: same as the original prologue's てへぺりんこ (MC00_00_09_06:542, user-confirmed pose)
    'r_tehe':      ('RKayamoriDefault', 'Pose_03', 'Special1', 'EyeLeftDir', 'Mouth_01'),
    'r_panic':     ('RKayamoriDefault', 'Pose_01', 'Nervous', 'EyeOpen', 'Mouth_03'),
    # after the scolding, as in the original clock-position lesson (MC01_07_03_00:425)
    'r_dejected':  ('RKayamoriDefault', 'Pose_01', 'Fatigue', 'EyeOpen', 'Mouth_01'),
    'r_excited':   ('RKayamoriDefault', 'Pose_03', 'Joy2', 'EyeOpen', 'Mouth_03'),
    'r_littlejoy': ('RKayamoriDefault', 'Pose_01', 'LittleJoy', 'EyeOpen', 'Mouth_01'),
    'r_serious':   ('RKayamoriDefault', 'Pose_01', 'Serious', 'EyeOpen', 'Mouth_01'),
    'r_grin':      ('RKayamoriDefault', 'Pose_05', 'Joy2', 'EyeOpen', 'Mouth_03'),
    'r_soulmate':  ('RKayamoriDefault', 'Pose_04', 'Special2', 'EyeClose', 'Mouth_03'),
    'r_code':      ('RKayamoriDefault', 'Pose_05', 'Superiority', 'EyeOpen', 'Mouth_03'),
    't_neutral':   ('STezukaDefault', 'Pose_01', 'Serious', 'EyeOpen', 'Mouth_01'),
    't_shout':     ('STezukaDefault', 'Pose_01', 'Shout', 'EyeOpen', 'Mouth_01'),
    'y_shout':     ('YIzumiDefault', 'Pose_02', 'Shout', 'EyeOpen', 'Mouth_01'),
    'y_sigh':      ('YIzumiDefault', 'Pose_03', 'LittleSuperiority', 'EyeClose', 'Mouth_01'),
}


def main():
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    sheet_path = sys.argv[sys.argv.index('--sheet') + 1] if '--sheet' in sys.argv else None
    force = '--force' in sys.argv
    loaded = {}
    tiles = []
    for name, (char, pose, face, eyes, mouth) in VARIANTS.items():
        target = out / f'{name}.png'
        if force or not target.exists():
            ch = loaded.get(char) or loaded.setdefault(char, Character(EDITOR / 'extracted', char))
            ch.presets[name.replace('_', '')] = {'Pose': pose, 'Face': face, 'Eyes': eyes, 'Mouth': mouth}
            image, _ = ch.render(name.replace('_', ''), 1024, 1368, 2)
            image.save(target)
            print('rendered', name)
        if sheet_path:
            im = Image.open(target).convert('RGBA')
            crop = im.crop((192, 300, 832, 1180)).resize((320, 440))
            tile = Image.new('RGB', (320, 464), (40, 40, 48))
            tile.paste(crop, (0, 0), crop)
            ImageDraw.Draw(tile).text((6, 446), f'{name}: {pose[-2:]} {face} {eyes[3:]} {mouth[-2:]}', fill=(255, 255, 255))
            tiles.append(tile)
    if sheet_path:
        cols = 8
        rows = (len(tiles) + cols - 1) // cols
        sheet = Image.new('RGB', (cols * 324, rows * 468), (20, 20, 20))
        for i, t in enumerate(tiles):
            sheet.paste(t, ((i % cols) * 324, (i // cols) * 468))
        sheet.save(sheet_path)
        print('sheet', sheet_path, len(tiles))


if __name__ == '__main__':
    main()
