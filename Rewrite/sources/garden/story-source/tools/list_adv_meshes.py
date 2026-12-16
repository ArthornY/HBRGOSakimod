# List the non-face mesh groups of HBR ADV characters (read-only): which layers exist besides
# Mesh/Body/<Pose> and the face parts, with exact camera depth, material render queue and object order.
# The stock renderer (render_adv_character.py) only draws Mesh/Body/<Pose> plus the face parts.
# Usage: python -I list_adv_meshes.py CHARACTER [CHARACTER ...]
import sys
from collections import defaultdict
from pathlib import Path

EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / 'tools'))
from render_adv_character import Character, pointer  # noqa: E402

sys.stdout.reconfigure(encoding='utf-8', errors='replace')
for name in sys.argv[1:]:
    ch = Character(EDITOR / 'extracted', name)
    groups = defaultdict(list)
    roots = defaultdict(int)
    order = 0
    for key, obj in ch.objects.items():
        if obj.type.name != 'MeshFilter':
            continue
        order += 1
        go = pointer(ch.tree(key)['m_GameObject'])
        path = ch.hierarchy(go)
        head, _, rel = path.partition('/Mesh/')
        roots[head + ('  <- renderer root' if head == ch.root_path else '')] += 1
        top = rel.split('/')[0]
        if top == 'Face':
            continue
        rel = ('' if head == ch.root_path else f'[{head}] ') + rel
        z = (ch.view @ ch.world(ch.transform_by_go[go]))[2, 3]
        renderer = ch.mesh_renderers.get(go, {})
        mats = renderer.get('m_Materials', [])
        queue = ch.tree(pointer(mats[0])).get('m_CustomRenderQueue') if mats else None
        sib = ch.transforms[ch.transform_by_go[go]]
        groups[top].append((rel, f'{z:.6f}', queue, renderer.get('m_SortingOrder', 0), order))
    print(f'== {name}  presets={list(ch.presets)}  mesh roots={dict(roots)}')
    for top, rows in groups.items():
        print(f'  [{top}]')
        for rel, z, queue, sort, idx in rows:
            print(f'     {rel:40s} z={z} queue={queue} sort={sort} enum#{idx}')
    # order of children under Mesh/ as stored in the transform (Unity sibling order)
    mesh_go = None
    for go, tree in ch.game_objects.items():
        if ch.hierarchy(go) == ch.root_path + '/Mesh':
            mesh_go = go
    if mesh_go:
        kids = ch.transforms[ch.transform_by_go[mesh_go]]['m_Children']
        names = [ch.game_objects[pointer(ch.transforms[pointer(k)]['m_GameObject'])]['m_Name'] for k in kids]
        print('  sibling order under Mesh/:', ' > '.join(names))
