# Print C# parameter names of the game's LuaMethod bindings from the decoded IL2CPP metadata (read-only).
# Usage: python -I lua_method_params.py CLASS METHOD [METHOD ...]
import json, struct, sys
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
A = Path(r'D:\stsmod\HeavenBurnsRedEditor\analysis\story-loader')
b = (A / 'global-metadata.decoded.dat').read_bytes()
so, sc = struct.unpack_from('<II', b, 24)
po, pc = struct.unpack_from('<II', b, 0x58)


def s(i):
    return b[so + i: b.index(0, so + i)].decode('utf8', 'replace') if 0 <= i < sc else '?'


cls, names = sys.argv[1], set(sys.argv[2:])
methods = json.loads((A / 'methods.json').read_text(encoding='utf8'))
for m in methods:
    if m['class'] == cls and (not names or m['name'] in names):
        params = []
        if m['parameterStart'] != 0xFFFFFFFF:
            for k in range(m['parameterCount']):
                name_index = struct.unpack_from('<I', b, po + (m['parameterStart'] + k) * 12)[0]
                params.append(s(name_index))
        print(f"{m['name']}({', '.join(params)})")
