# Decode non-story HBR Lua TextAssets (Base64 + AES-128-CBC, same scheme as the story decoder).
# Read-only on the unpacked library; writes plain .lua copies to OUT_DIR.
# Usage: python -I decode_lua_assets.py OUT_DIR ASSET_PATH_SUFFIX [...]
#   e.g. Foundation/adv_system.bytes Include/Teheperinko.bytes
import base64, json, sys
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / '.deps'))
from Crypto.Cipher import AES  # noqa: E402

params = json.loads((EDITOR / 'analysis' / 'story-loader' / 'lua-parameters.json').read_text(encoding='utf-8-sig'))
key, iv = bytes.fromhex(params['key_hex']), bytes.fromhex(params['iv_hex'])
out = Path(sys.argv[1])
out.mkdir(parents=True, exist_ok=True)
wanted = {'Assets/Lua/' + s: s for s in sys.argv[2:]}
found = {}
with (EDITOR / 'extracted' / 'text-index.jsonl').open(encoding='utf-8') as f:
    for line in f:
        item = json.loads(line)
        for ap in item.get('asset_paths', []):
            if ap in wanted:
                found[ap] = item
for ap, short in wanted.items():
    item = found.get(ap)
    if not item:
        print('MISSING', short)
        continue
    raw = (EDITOR / 'extracted' / item['path']).read_bytes()
    data = AES.new(key, AES.MODE_CBC, iv).decrypt(base64.b64decode(raw))
    pad = data[-1]
    if not 1 <= pad <= 16 or data[-pad:] != bytes([pad]) * pad:
        print('BAD PADDING', short)
        continue
    text = data[:-pad].decode('utf-8')
    target = out / (short.replace('/', '__').replace('.bytes', '.lua'))
    target.write_text(text, encoding='utf-8')
    print(f'ok {short} -> {target.name} ({len(text)} chars)')
