# Render HBR ADV expression variants (差分) from the unpacked library, read-only on the library.
# Every variant is a full 1024x1368 frame from the same ADV camera, so swapping faces keeps the body in place.
# Usage as a module: render(spec, out_dir, force=False) with spec = {name: (character, pose, face, eyes, mouth)}
# Usage as a script:  python -I render_variants.py SPEC.json OUT_DIR [--force]
import json, sys
from pathlib import Path

EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / 'tools'))
sys.path.insert(0, str(Path(__file__).resolve().parent))
# FullCharacter also draws BodyFront (东城司's arms) and the default option layers, which the stock renderer skips.
from adv_full import FullCharacter as Character  # noqa: E402


def render(spec, out_dir, force=False):
    out_dir = Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    loaded = {}
    rendered = []
    for name, (char, pose, face, eyes, mouth) in spec.items():
        target = out_dir / f'{name}.png'
        if target.exists() and not force:
            continue
        ch = loaded.get(char) or loaded.setdefault(char, Character(EDITOR / 'extracted', char))
        key = 'v' + ''.join(c for c in name if c.isalnum())
        ch.presets[key] = {'Pose': pose, 'Face': face, 'Eyes': eyes, 'Mouth': mouth}
        image, _ = ch.render(key, 1024, 1368, 2)
        image.save(target)
        rendered.append(name)
    return rendered


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    spec = json.loads(Path(sys.argv[1]).read_text(encoding='utf-8'))
    done = render({k: tuple(v) for k, v in spec.items()}, sys.argv[2], '--force' in sys.argv)
    print('rendered', len(done), done)
