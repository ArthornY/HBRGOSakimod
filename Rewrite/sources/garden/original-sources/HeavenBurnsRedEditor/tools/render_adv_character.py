"""Render a static HBR ADV character from its extracted Unity mesh layers.

Reads local CAB objects and the exported atlas; never opens or changes the game.
This is a bounded renderer for the orthographic, unlit ADV mesh format, not a
general Unity/3D/Spine importer. Pose, face, eyes and mouth come from AdvPreset.
"""
from __future__ import annotations

import argparse
from functools import lru_cache
import json
from pathlib import Path
import sys
import warnings

PROJECT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(PROJECT / ".deps"))
import numpy as np
from PIL import Image
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

DISPLAY_NAMES = {
    "YIzumiDefault": "和泉由希", "RKayamoriDefault": "茅森月歌",
    "MAikawaDefault": "逢川惠", "TTojoDefault": "东城司",
    "KAsakuraDefault": "朝仓可怜", "TKunimiDefault": "国见玉",
}
PRESET_NAMES = {"Default": "默认", "Surprise": "惊讶", "Amazed": "吃惊", "GlassesShout": "扶镜大喊", "GlassesShoutHD": "扶镜大喊 高清"}


def pointer(value: dict) -> int:
    if value.get("m_FileID", 0) != 0:
        raise ValueError("Selected character layer depends on an external CAB.")
    return value["m_PathID"]


def trs(tree: dict) -> np.ndarray:
    q = tree["m_LocalRotation"]
    x, y, z, w = (q[key] for key in ("x", "y", "z", "w"))
    norm = x*x + y*y + z*z + w*w
    if not np.isclose(norm, 1, atol=0.002):
        raise ValueError("Invalid transform quaternion")
    matrix = np.eye(4, dtype=np.float64)
    matrix[:3, :3] = [
        [1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
        [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
        [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)],
    ]
    matrix[:3, :3] *= [tree["m_LocalScale"][key] for key in ("x", "y", "z")]
    matrix[:3, 3] = [tree["m_LocalPosition"][key] for key in ("x", "y", "z")]
    return matrix


class Character:
    def __init__(self, extracted: Path, character: str):
        self.extracted = extracted
        self.character = character
        candidates = []
        with (extracted / "image-index.jsonl").open(encoding="utf-8") as stream:
            for line in stream:
                item = json.loads(line)
                if item["name"] == character + "Adv" and any("/AdvCharacterHigh/" in path for path in item.get("asset_paths", [])):
                    candidates.append(item)
        if len(candidates) != 1:
            raise ValueError(f"Expected one high-resolution ADV atlas for {character}; found {len(candidates)}")
        self.atlas_record = candidates[0]
        image_path = extracted / self.atlas_record["path"]
        cab_path = extracted / "unity" / self.atlas_record["bundle_key"] / "raw" / self.atlas_record["serialized_file"]
        UnityPy.config.FALLBACK_UNITY_VERSION = "2022.3.62f2"
        with warnings.catch_warnings():
            warnings.simplefilter("ignore")
            self.environment = UnityPy.load(str(cab_path))
        self.objects = {obj.path_id: obj for obj in self.environment.objects}
        self.game_objects = {key: self.tree(key) for key, obj in self.objects.items() if obj.type.name == "GameObject"}
        self.transforms = {key: self.tree(key) for key, obj in self.objects.items() if obj.type.name in ("Transform", "RectTransform")}
        self.transform_by_go = {pointer(tree["m_GameObject"]): key for key, tree in self.transforms.items()}
        self.mesh_renderers = {pointer(self.tree(key)["m_GameObject"]): self.tree(key) for key, obj in self.objects.items() if obj.type.name == "MeshRenderer"}
        script_names = {key: self.tree(key)["m_Name"] for key, obj in self.objects.items() if obj.type.name == "MonoScript"}
        self.renderer = None
        self.presets = None
        for key, obj in self.objects.items():
            if obj.type.name != "MonoBehaviour":
                continue
            tree = self.tree(key)
            script = script_names.get(tree["m_Script"]["m_PathID"])
            if script == "AdvCharacterRenderer":
                if self.renderer is not None:
                    raise ValueError("Multiple character renderers are not supported")
                self.renderer = tree
            elif script == "AdvCharacterPreset":
                self.presets = {preset["presetName"]: {region["type"]: region["name"] for region in preset["regionList"]} for preset in tree["presetList"]}
        if not self.renderer or self.presets is None:
            raise ValueError("The CAB lacks readable ADV renderer/preset data")
        self.preset_sources = {name: "AdvPreset.asset" for name in self.presets}
        self.root_path = self.hierarchy(pointer(self.renderer["m_GameObject"]))
        # Some original characters ship an empty preset list. Only offer the two
        # conventional editor recipes when every named layer actually exists.
        available_paths = {self.hierarchy(pointer(self.tree(key)["m_GameObject"])) for key, obj in self.objects.items() if obj.type.name == "MeshFilter"}
        for name, face in [("Default", "Neutral"), ("Surprise", "Surprise")]:
            body = self.root_path + "/Mesh/Body/Pose_01"
            face_root = self.root_path + "/Mesh/Face/Pose_01/" + face + "/"
            required = {body, face_root + "Eye/EyeOpen", face_root + "Mouth/Mouth_01", face_root + "Eyebrow/Eyebrow"}
            if name not in self.presets and required.issubset(available_paths):
                self.presets[name] = {"Pose": "Pose_01", "Face": face, "Eyes": "EyeOpen", "Mouth": "Mouth_01"}
                self.preset_sources[name] = "Editor recipe verified against existing mesh hierarchy; source preset list has no such entry"
        self.camera = self.tree(pointer(self.renderer["_renderCamera"]))
        if not self.camera["orthographic"]:
            raise ValueError("Only orthographic ADV cameras are supported")
        self.view = np.linalg.inv(self.world(self.transform_by_go[pointer(self.camera["m_GameObject"])]))
        self.atlas = np.asarray(Image.open(image_path).convert("RGBA"), dtype=np.float32) / 255
        # Interpolate premultiplied pixels to avoid dark fringes along transparent hair.
        self.atlas[:, :, :3] *= self.atlas[:, :, 3:4]

    @lru_cache(maxsize=None)
    def tree(self, key: int) -> dict:
        return self.objects[key].read_typetree()

    @lru_cache(maxsize=None)
    def world(self, key: int) -> np.ndarray:
        tree = self.transforms[key]
        local = trs(tree)
        parent = pointer(tree["m_Father"])
        return self.world(parent) @ local if parent else local

    @lru_cache(maxsize=None)
    def hierarchy(self, go: int) -> str:
        parent = pointer(self.transforms[self.transform_by_go[go]]["m_Father"])
        name = self.game_objects[go]["m_Name"]
        return self.hierarchy(pointer(self.transforms[parent]["m_GameObject"])) + "/" + name if parent else name

    def layers(self, preset_name: str) -> list[dict]:
        if preset_name not in self.presets:
            raise ValueError(f"Unknown preset {preset_name}; available: {', '.join(self.presets)}")
        preset = self.presets[preset_name]
        body_path = self.root_path + "/Mesh/Body/" + preset["Pose"]
        face_path = self.root_path + "/Mesh/Face/" + preset["Pose"] + "/" + preset["Face"] + "/"
        selected = []
        for key, obj in self.objects.items():
            if obj.type.name != "MeshFilter":
                continue
            tree = self.tree(key)
            go = pointer(tree["m_GameObject"])
            path = self.hierarchy(go)
            suffix = path[len(face_path):] if path.startswith(face_path) else ""
            if path != body_path and suffix not in ("Eye/" + preset["Eyes"], "Mouth/" + preset["Mouth"], "Eyebrow/Eyebrow") and not suffix.startswith("Misc/"):
                continue
            self.check_material(go)
            mesh_id = pointer(tree["m_Mesh"])
            mesh = self.objects[mesh_id].read()
            if mesh.m_BindPose or mesh.m_Skin:
                raise ValueError("Skeletal mesh requires a separate renderer; refusing a misleading flat image")
            handler = MeshHandler(mesh)
            handler.process()
            vertices = np.asarray(handler.m_Vertices, dtype=np.float64)
            if vertices.ndim != 2 or vertices.shape[1] != 3 or handler.m_UV0 is None:
                raise ValueError("Mesh lacks expected position/UV channels")
            positions = np.column_stack((vertices, np.ones(len(vertices))))
            positions = (self.view @ self.world(self.transform_by_go[go]) @ positions.T).T[:, :3]
            if np.ptp(positions[:, 2]) > 0.01:
                raise ValueError("Non-planar mesh needs general depth rasterization")
            selected.append({"path": path, "mesh_id": mesh_id, "vertices": positions,
                             "uv": np.asarray(handler.m_UV0, dtype=np.float64),
                             "triangles": [triangle for submesh in handler.get_triangles() for triangle in submesh]})
        if not any(layer["path"] == body_path for layer in selected) or len(selected) < 4:
            raise ValueError("Preset did not resolve to a body and complete face layers")
        # The local camera looks along +Z. Composite the farther transparent planes first.
        selected.sort(key=lambda layer: float(layer["vertices"][:, 2].mean()), reverse=True)
        return selected

    def check_material(self, go: int) -> None:
        renderer = self.mesh_renderers.get(go)
        if renderer is None or len(renderer.get("m_Materials", [])) != 1 or renderer.get("m_SortingOrder", 0) != 0:
            raise ValueError("Selected layer requires unsupported material/sorting behavior")
        material = self.tree(pointer(renderer["m_Materials"][0]))
        properties = material["m_SavedProperties"]
        textures = dict(properties["m_TexEnvs"])
        texture = textures.get("_MainTex", {})
        if pointer(texture.get("m_Texture", {"m_PathID": 0})) != self.atlas_record["path_id"]:
            raise ValueError("Selected layer does not use the indexed atlas")
        if texture.get("m_Scale") != {"x": 1.0, "y": 1.0} or texture.get("m_Offset") != {"x": 0.0, "y": 0.0}:
            raise ValueError("Material uses unsupported UV scaling/offset")
        colors = dict(properties["m_Colors"])
        for field, expected in [("_Color", 1), ("_ColorScale", 1), ("_ColorOffset", 0)]:
            if field in colors and any(value != expected for value in colors[field].values()):
                raise ValueError("Material uses unsupported tint/offset")

    def render(self, preset_name: str, width: int, height: int, supersample: int) -> tuple[Image.Image, dict]:
        layers = self.layers(preset_name)
        render_width, render_height = width * supersample, height * supersample
        output = np.zeros((render_height, render_width, 4), dtype=np.float32)
        half_y = float(self.camera["orthographic size"])
        half_x = half_y * width / height
        layer_report = []
        for layer in layers:
            screen = layer["vertices"].copy()
            screen[:, 0] = (screen[:, 0] / (2*half_x) + 0.5) * render_width
            screen[:, 1] = (0.5 - screen[:, 1] / (2*half_y)) * render_height
            raster = rasterize(screen, layer["uv"], layer["triangles"], self.atlas, render_width, render_height)
            output[:, :, :3] = raster[:, :, :3] + output[:, :, :3] * (1-raster[:, :, 3:4])
            output[:, :, 3:4] = raster[:, :, 3:4] + output[:, :, 3:4] * (1-raster[:, :, 3:4])
            layer_report.append({"hierarchy": layer["path"], "mesh_id": layer["mesh_id"], "triangles": len(layer["triangles"]),
                                 "camera_depth": float(layer["vertices"][:, 2].mean()),
                                 "screen_bounds": [float(screen[:, 0].min()/supersample), float(screen[:, 1].min()/supersample), float(screen[:, 0].max()/supersample), float(screen[:, 1].max()/supersample)]})
        alpha = output[:, :, 3:4]
        output[:, :, :3] = np.divide(output[:, :, :3], alpha, out=np.zeros_like(output[:, :, :3]), where=alpha > 1e-6)
        image = Image.fromarray(np.clip(np.rint(output*255), 0, 255).astype(np.uint8), "RGBA")
        if supersample != 1:
            image = image.resize((width, height), Image.Resampling.LANCZOS)
        report = {"character": self.character, "preset": preset_name, "regions": self.presets[preset_name], "size": [width, height],
                  "preset_source": self.preset_sources.get(preset_name, "Explicit user-selected region recipe"),
                  "camera": {"orthographic_size": half_y, "source_width": self.renderer["_textureWidth"], "source_height": self.renderer["_textureHeight"]},
                  "source_atlas": self.atlas_record["path"], "source_bundle": self.atlas_record["bundle_key"], "layers": layer_report,
                  "method": "Unity transform hierarchy + orthographic projection + textured triangle rasterization; no atlas rectangle cutouts"}
        return image, report


def rasterize(vertices: np.ndarray, uv: np.ndarray, triangles: list, atlas: np.ndarray, width: int, height: int) -> np.ndarray:
    """Barycentric UV interpolation with bilinear sampling into one planar layer."""
    layer = np.zeros((height, width, 4), dtype=np.float32)
    coverage = np.zeros((height, width), dtype=bool)
    texture_height, texture_width = atlas.shape[:2]
    for triangle in triangles:
        if len(triangle) != 3:
            raise ValueError("Non-triangle topology")
        ids = np.asarray(triangle, dtype=np.int32)
        p = vertices[ids, :2]
        low = np.maximum(np.floor(p.min(axis=0)).astype(int), [0, 0])
        high = np.minimum(np.ceil(p.max(axis=0)).astype(int), [width, height])
        if np.any(high <= low):
            continue
        basis = np.column_stack((p[1]-p[0], p[2]-p[0]))
        if abs(np.linalg.det(basis)) < 1e-9:
            continue
        yy, xx = np.mgrid[low[1]:high[1], low[0]:high[0]]
        coords = np.stack((xx+0.5-p[0, 0], yy+0.5-p[0, 1]), axis=-1)
        weights = coords @ np.linalg.inv(basis).T
        b, c = weights[:, :, 0], weights[:, :, 1]
        a = 1-b-c
        inside = (a >= -1e-7) & (b >= -1e-7) & (c >= -1e-7)
        if not np.any(inside):
            continue
        interior = (a > 1e-7) & (b > 1e-7) & (c > 1e-7)
        existing = coverage[low[1]:high[1], low[0]:high[0]]
        if np.any(existing & interior):
            raise ValueError("Overlapping triangle interiors require a general depth renderer")
        existing |= interior
        st = a[:, :, None]*uv[ids[0]] + b[:, :, None]*uv[ids[1]] + c[:, :, None]*uv[ids[2]]
        tx = np.clip(st[:, :, 0]*texture_width-0.5, 0, texture_width-1)
        ty = np.clip((1-st[:, :, 1])*texture_height-0.5, 0, texture_height-1)
        x0, y0 = np.floor(tx).astype(np.int32), np.floor(ty).astype(np.int32)
        x1, y1 = np.minimum(x0+1, texture_width-1), np.minimum(y0+1, texture_height-1)
        fx, fy = (tx-x0)[:, :, None], (ty-y0)[:, :, None]
        sampled = (atlas[y0, x0]*(1-fx) + atlas[y0, x1]*fx)*(1-fy) + (atlas[y1, x0]*(1-fx) + atlas[y1, x1]*fx)*fy
        # Adjacent triangles share boundaries, so assign within the mesh layer and
        # alpha-composite once per mesh, avoiding doubled alpha along seams.
        destination = layer[low[1]:high[1], low[0]:high[0]]
        destination[inside] = sampled[inside]
    return layer


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--extracted", type=Path, default=PROJECT / "extracted")
    parser.add_argument("--character", default="YIzumiDefault")
    parser.add_argument("--presets", nargs="+", default=["Default", "Surprise"])
    parser.add_argument("--output", type=Path)
    parser.add_argument("--variant", help="Name a custom variant based on one selected preset")
    parser.add_argument("--pose", help="Override the preset's pose, e.g. Pose_02")
    parser.add_argument("--face", help="Override the preset's face, e.g. Shout2")
    parser.add_argument("--eyes", help="Override the preset's eyes, e.g. EyeOpen")
    parser.add_argument("--mouth", help="Override the preset's mouth, e.g. Mouth_03")
    parser.add_argument("--overwrite", action="store_true", help="Replace previously generated renders of the same name")
    parser.add_argument("--width", type=int, default=1024)
    parser.add_argument("--height", type=int, default=1368)
    parser.add_argument("--supersample", type=int, choices=(1, 2), default=1)
    args = parser.parse_args()
    if not 64 <= args.width <= 2048 or not 64 <= args.height <= 2736:
        parser.error("Output dimensions exceed the supported range")
    if not args.character.isalnum() or any(not preset.isalnum() for preset in args.presets):
        parser.error("Character and preset names must be alphanumeric")
    overrides = {key: value for key, value in [("Pose", args.pose), ("Face", args.face), ("Eyes", args.eyes), ("Mouth", args.mouth)] if value}
    if any(not value.replace("_", "").isalnum() for value in overrides.values()):
        parser.error("Region names must be alphanumeric or underscore")
    if (overrides or args.variant) and (len(args.presets) != 1 or not args.variant or not args.variant.isalnum()):
        parser.error("Custom regions require --variant NAME and exactly one --presets base preset")
    extracted = args.extracted.resolve()
    output = (args.output or extracted / "characters").resolve()
    character = Character(extracted, args.character)
    if args.variant:
        character.presets[args.variant] = {**character.presets[args.presets[0]], **overrides}
        args.presets = [args.variant]
    output.mkdir(parents=True, exist_ok=True)
    index_file = extracted / "character-index.jsonl"
    entries = {}
    if index_file.exists():
        for line in index_file.read_text(encoding="utf-8").splitlines():
            item = json.loads(line)
            virtual = item.get("asset_paths", [""])[0].split("/")
            if len(virtual) == 4 and virtual[:2] == ["Rendered", "Character"]:
                character_id, variant = virtual[2:]
                item["name"] = f"{DISPLAY_NAMES.get(character_id, character_id)} · {PRESET_NAMES.get(variant, variant)} {character_id} {variant}"
            entries[item["path"]] = item
    for preset in args.presets:
        file = output / f"{args.character}-{preset}.png"
        trimmed_file = file.with_stem(file.stem + "-trimmed")
        if (file.exists() or trimmed_file.exists()) and not args.overwrite:
            raise FileExistsError(f"Refusing to overwrite an existing render: {file}")
        image, report = character.render(preset, args.width, args.height, args.supersample)
        bounds = image.getchannel("A").getbbox()
        if bounds is None:
            raise ValueError("Character render is fully transparent")
        trimmed = image.crop(bounds)
        report["trimmed_path"] = trimmed_file.relative_to(extracted).as_posix()
        report["trim_bounds"] = bounds
        image.save(file)
        trimmed.save(trimmed_file)
        file.with_suffix(".json").write_text(json.dumps(report, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
        relative = trimmed_file.relative_to(extracted).as_posix()
        entries[relative] = {"name": f"{DISPLAY_NAMES.get(args.character, args.character)} · {PRESET_NAMES.get(preset, preset)} {args.character} {preset}",
                             "path": relative, "width": trimmed.width, "height": trimmed.height,
                             "asset_paths": [f"Rendered/Character/{args.character}/{preset}"],
                             "source_atlas": character.atlas_record["path"], "regions": character.presets[preset]}
        print(json.dumps({"path": str(file), "trimmed": str(trimmed_file), "size": image.size, "alpha_bbox": bounds, "layers": len(report["layers"])}, ensure_ascii=False))
    temporary = index_file.with_suffix(".jsonl.tmp")
    temporary.write_text("".join(json.dumps(entries[key], ensure_ascii=False)+"\n" for key in sorted(entries)), encoding="utf-8")
    temporary.replace(index_file)


if __name__ == "__main__":
    main()
