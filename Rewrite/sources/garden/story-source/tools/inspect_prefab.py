# Summarize an HBR effect prefab from the unpacked library (read-only):
# hierarchy, component types, MonoBehaviour script names with a few scalar fields,
# particle-system main settings, renderer materials, shader names and textures.
# Usage: python -I inspect_prefab.py BUNDLE_KEY ROOT_NAME [ROOT_NAME ...]
import json, sys, warnings
from pathlib import Path

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
EX = Path(r'D:\stsmod\HeavenBurnsRedEditor\extracted')
sys.path.insert(0, r'D:\stsmod\HeavenBurnsRedEditor\.deps')
import UnityPy  # noqa: E402

UnityPy.config.FALLBACK_UNITY_VERSION = '2022.3.62f2'
bundle = sys.argv[1]
raw = EX / 'unity' / bundle / 'raw'
envs = []
with warnings.catch_warnings():
    warnings.simplefilter('ignore')
    for cab in sorted(raw.iterdir()):
        if cab.is_file() and cab.name.startswith('CAB-') and not cab.suffix:
            envs.append(UnityPy.load(str(cab)))
objs = {}
for env in envs:
    for o in env.objects:
        objs[o.path_id] = o


def tree(pid):
    try:
        return objs[pid].read_typetree()
    except Exception as exc:  # noqa: BLE001
        return {'_error': str(exc)}


def pid(ref):
    return ref.get('m_PathID', 0) if isinstance(ref, dict) else 0


script_names = {}
for k, o in objs.items():
    if o.type.name == 'MonoScript':
        script_names[k] = tree(k).get('m_ClassName') or tree(k).get('m_Name')


def scalars(d, depth=0, prefix=''):
    out = []
    for key, val in d.items():
        if key.startswith('m_') and key in ('m_GameObject', 'm_Script', 'm_Enabled', 'm_EditorHideFlags', 'm_Name', 'm_EditorClassIdentifier'):
            continue
        if isinstance(val, (int, float, str, bool)) and len(out) < 18:
            out.append(f'{prefix}{key}={val}')
        elif isinstance(val, dict) and depth < 1 and len(out) < 18 and set(val) <= {'x', 'y', 'z', 'w', 'r', 'g', 'b', 'a'}:
            out.append(f'{prefix}{key}=' + ','.join(f'{v:.3g}' if isinstance(v, float) else str(v) for v in val.values()))
    return out


def material(mid):
    m = tree(mid)
    shader = tree(pid(m.get('m_Shader', {}))) if pid(m.get('m_Shader', {})) in objs else {}
    props = m.get('m_SavedProperties', {})
    texs = []
    for name, env in props.get('m_TexEnvs', []):
        t = pid(env.get('m_Texture', {}))
        if t and t in objs:
            texs.append(f'{name}:{tree(t).get("m_Name")}')
    cols = [f'{n}=' + ','.join(f'{v:.2f}' for v in c.values()) for n, c in props.get('m_Colors', [])][:4]
    floats = [f'{n}={v:.3g}' for n, v in props.get('m_Floats', []) if isinstance(v, (int, float))][:8]
    sname = shader.get('m_ParsedForm', {}).get('m_Name') if shader else None
    return f'material {m.get("m_Name")} shader={sname or "?"} tex=[{", ".join(texs)}] colors=[{"; ".join(cols)}] floats=[{", ".join(floats)}]'


def walk(go_id, depth):
    go = tree(go_id)
    print('  ' * depth + f'- {go.get("m_Name")}' + ('' if go.get('m_IsActive', 1) else ' (inactive)'))
    transform = None
    for comp in go.get('m_Component', []):
        cid = pid(comp.get('component', {}))
        if cid not in objs:
            continue
        o = objs[cid]
        t = o.type.name
        if t in ('Transform', 'RectTransform'):
            transform = cid
            continue
        d = tree(cid)
        if t == 'MonoBehaviour':
            name = script_names.get(pid(d.get('m_Script', {})), '?')
            print('  ' * depth + f'    [{name}] ' + '; '.join(scalars(d)))
        elif t == 'ParticleSystem':
            mm = d.get('InitialModule', {})
            def curve(c):
                return c.get('scalar') if isinstance(c, dict) else c
            print('  ' * depth + f'    [ParticleSystem] duration={d.get("lengthInSec")} loop={d.get("looping")} '
                  f'life={curve(mm.get("startLifetime", {}))} size={curve(mm.get("startSize", {}))} '
                  f'speed={curve(mm.get("startSpeed", {}))} max={mm.get("maxNumParticles")}')
        elif t.endswith('Renderer'):
            for mref in d.get('m_Materials', []):
                if pid(mref) in objs:
                    print('  ' * depth + f'    [{t}] ' + material(pid(mref)))
        else:
            print('  ' * depth + f'    [{t}] ' + '; '.join(scalars(d)[:8]))
    if transform:
        for child in tree(transform).get('m_Children', []):
            cgo = pid(tree(pid(child)).get('m_GameObject', {}))
            if cgo in objs:
                walk(cgo, depth + 1)


roots = set(sys.argv[2:])
for k, o in objs.items():
    if o.type.name == 'GameObject':
        d = tree(k)
        if d.get('m_Name') in roots:
            # only real roots: transform without father
            tr = [pid(c.get('component', {})) for c in d.get('m_Component', [])]
            tr = [t for t in tr if t in objs and objs[t].type.name in ('Transform', 'RectTransform')]
            if tr and pid(tree(tr[0]).get('m_Father', {})) == 0:
                print(f'=== {d.get("m_Name")} (pid {k})')
                walk(k, 0)
