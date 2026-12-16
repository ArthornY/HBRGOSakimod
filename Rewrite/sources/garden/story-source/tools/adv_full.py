# Full HBR ADV character renderer (read-only on the unpacked library).
#
# The stock renderer (HeavenBurnsRedEditor/tools/render_adv_character.py, left unchanged) draws only
# Mesh/Body/<Pose> plus the face parts. Original characters can also carry:
#   - Mesh/BodyFront/<Pose>: part of the body (listed in AdvCharacterBody._targetMeshes),
#     e.g. 东城司's arms and hands;
#   - Mesh/Option_<Family>_<State>/<Pose>: switched in scripts by Adv.faceChange(char, Family, State)
#     (enum.lua: AdvCharacterCheek.CheekOn = "Cheek_On", AdvCharacterMask.MaskOnDefault = "Mask_On_Default").
#     The group whose name ends in "_Default" is what shows when a script never touches the option,
#     e.g. 茅森月歌's Option_Item_On_Default.
# FullCharacter adds those layers. Draw order: the stock depth sort, then hierarchy order
# (Body > BodyFront > Face > Option_*, the sibling order under Mesh/) for layers at the same depth.
import re
import sys
from pathlib import Path

import numpy as np

EDITOR = Path(r'D:\stsmod\HeavenBurnsRedEditor')
sys.path.insert(0, str(EDITOR / 'tools'))
import render_adv_character as stock  # noqa: E402
from render_adv_character import Character, pointer  # noqa: E402


class FullCharacter(Character):
    def __init__(self, extracted, character):
        super().__init__(extracted, character)
        self.mesh_by_path = {}
        for key, obj in self.objects.items():
            if obj.type.name == 'MeshFilter':
                self.mesh_by_path[self.hierarchy(pointer(self.tree(key)['m_GameObject']))] = key
        mesh_root = self.root_path + '/Mesh'
        self.groups = []  # direct children of Mesh/, in sibling (hierarchy) order
        for go in self.game_objects:
            if self.hierarchy(go) == mesh_root:
                for child in self.transforms[self.transform_by_go[go]]['m_Children']:
                    self.groups.append(self.game_objects[pointer(self.transforms[pointer(child)]['m_GameObject'])]['m_Name'])
        self.options = {}  # family -> {'states': [...], 'default': state}
        for group in self.groups:
            m = re.fullmatch(r'Option_([A-Za-z0-9]+)_(.+)', group)
            if not m:
                continue
            family, state = m.groups()
            entry = self.options.setdefault(family, {'states': [], 'default': None})
            entry['states'].append(state)
            if state.endswith('_Default') or state == 'Default':
                entry['default'] = state

    def _layer(self, key):
        tree = self.tree(key)
        go = pointer(tree['m_GameObject'])
        self.check_material(go)
        mesh_id = pointer(tree['m_Mesh'])
        mesh = self.objects[mesh_id].read()
        if mesh.m_BindPose or mesh.m_Skin:
            raise ValueError('Skeletal mesh requires a separate renderer')
        handler = stock.MeshHandler(mesh)
        handler.process()
        vertices = np.asarray(handler.m_Vertices, dtype=np.float64)
        positions = np.column_stack((vertices, np.ones(len(vertices))))
        positions = (self.view @ self.world(self.transform_by_go[go]) @ positions.T).T[:, :3]
        if np.ptp(positions[:, 2]) > 0.01:
            raise ValueError('Non-planar mesh needs general depth rasterization')
        return {'path': self.hierarchy(go), 'mesh_id': mesh_id, 'vertices': positions,
                'uv': np.asarray(handler.m_UV0, dtype=np.float64),
                'triangles': [t for sub in handler.get_triangles() for t in sub]}

    def option_states(self, preset):
        chosen = {}
        overrides = preset.get('Options', {})
        for family, entry in self.options.items():
            state = overrides.get(family, entry['default'])
            if state is not None and state not in entry['states']:
                raise ValueError(f'{self.character}: option {family} has no state {state}; states: {entry["states"]}')
            chosen[family] = state
        unknown = set(overrides) - set(self.options)
        if unknown:
            raise ValueError(f'{self.character}: unknown options {sorted(unknown)}; available {sorted(self.options)}')
        return chosen

    def layers(self, preset_name):
        selected = super().layers(preset_name)
        preset = self.presets[preset_name]
        pose = preset['Pose']
        mesh_root = self.root_path + '/Mesh/'
        extra = [mesh_root + 'BodyFront/' + pose]
        for family, state in self.option_states(preset).items():
            if state is not None:
                extra.append(mesh_root + f'Option_{family}_{state}/' + pose)
        for path in extra:
            if path in self.mesh_by_path:
                selected.append(self._layer(self.mesh_by_path[path]))
        rank = {name: i for i, name in enumerate(self.groups)}

        def group_rank(layer):
            rel = layer['path'][len(mesh_root):] if layer['path'].startswith(mesh_root) else ''
            return rank.get(rel.split('/')[0], len(rank))

        # farther first; equal depth -> hierarchy order; stock order breaks remaining ties (stable sort)
        selected.sort(key=lambda layer: (-round(float(layer['vertices'][:, 2].mean()), 6), group_rank(layer)))
        return selected


def describe(ch, preset_name):
    rows = []
    for layer in ch.layers(preset_name):
        rel = layer['path'].split('/Mesh/', 1)[-1]
        rows.append(f"{float(layer['vertices'][:, 2].mean()):.6f}  {rel}")
    return rows
