"""Convert the five authored Studio previews into 31O stories. Never run Studio scripts."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath

ROOT = Path(__file__).resolve().parents[1]
SOURCES = ROOT / "sources/garden"
RUNTIME = ROOT / "runtime"
BOOKS = RUNTIME / "story/memory_upgrades"
ACTORS = ("ruka", "tsukasa", "karen", "megumi", "tama")
MEETINGS = {"tsukasa", "karen", "tama"}
PREFIX = "res://images/story/"
DEST = PREFIX + "memory_upgrades/"


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def require(condition, message):
    if not condition:
        raise ValueError(message)


def relocate(value, actor, media):
    if isinstance(value, dict):
        return {key: relocate(v, actor, media) for key, v in value.items()}
    if isinstance(value, list):
        return [relocate(v, actor, media) for v in value]
    if not isinstance(value, str) or not value.startswith("res://"):
        return value
    require(value.startswith(f"{PREFIX}recall_{actor}/") and value.endswith(".png")
            and ".." not in value and "\\" not in value, f"Unexpected artwork path {value}")
    relative = value[len(PREFIX):]
    media.add(relative)
    return DEST + relative


def read_page(page, presentation):
    # Studio lets the first line inherit the page cast. The upgrade reader starts empty.
    lines = page["lines"]
    require(lines and all(line["kind"] in {"narration", "dialogue", "thought"} for line in lines),
            f"Invalid dialogue in {page['id']}")
    stage = dict(presentation)
    if page.get("background"):
        stage["background"] = page["background"]
    if lines[0].get("characters") is None and page.get("characters"):
        lines[0]["characters"] = page["characters"]
    return stage, lines


def convert(actor, media):
    original = SOURCES / f"standalone/story/events/recall_{actor}_preview.json"
    preview = relocate(read_json(original), actor, media)
    require(preview["id"] == f"RECALL_{actor.upper()}_PREVIEW" and preview["schemaVersion"] == 1, original)
    pages = {page["id"]: page for page in preview["pages"]}
    ids = {"INITIAL", "MENU_2", "END", *(f"R{i}" for i in range(1, 8))}
    if actor in MEETINGS:
        ids.add("MEET")
    require(set(pages) == ids and len(preview["pages"]) == len(ids), f"Check Studio pages for {actor}")
    default = preview["presentation"]
    segments = []
    for level in range(1, 8):
        stage, lines = read_page(pages[f"R{level}"], default)
        segment = {"level": level, "perspectives": ["31o"], "lines": lines}
        if stage != default:
            segment["presentation"] = stage
        segments.append(segment)
    yield BOOKS / (actor + ".json"), {
        "schemaVersion": 1, "characterId": actor, "presentation": default, "segments": segments,
    }
    if actor in MEETINGS:
        page = pages["MEET"]
        stage, lines = read_page(page, default)
        # The host event keeps its choices and rewards. Inherited portrait defaults belong
        # to this one scene, not the rest of the host event.
        for line in lines:
            if not line.get("portrait") and line["kind"] == "thought" and stage.get("thoughtPortrait"):
                line["portrait"] = stage["thoughtPortrait"]
            if not line.get("portraitLayout") and stage.get("portraitLayout"):
                line["portraitLayout"] = stage["portraitLayout"]
        yield BOOKS / "encounters" / (actor + ".json"), {
            "id": actor.upper(), "background": stage["background"], "choicePortrait": stage["choicePortrait"],
            "characters": page.get("characters") or [], "lines": lines,
        }


def verify_sources():
    """Check the transfer manifest with the Studio PNGs in their runtime folder."""
    entries = read_json(SOURCES / "MANIFEST.json")["files"]
    images = set()
    paths = set()
    for entry in entries:
        path = PurePosixPath(entry["path"])
        require(not path.is_absolute() and ".." not in path.parts and "\\" not in str(path)
                and path not in paths, f"Unexpected path {path}")
        paths.add(path)
        file = SOURCES / path
        if entry["category"] == "preview_images":
            relative = path.relative_to("standalone/images/story").as_posix()
            images.add(relative)
            file = RUNTIME / DEST[6:] / relative
        require(file.stat().st_size == entry["size_bytes"] and
                hashlib.sha256(file.read_bytes()).hexdigest() == entry["sha256"], f"Source changed: {file}")
    return images


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="Regenerate the JSON files rather than compare them")
    args = parser.parse_args()
    media = set()
    targets = dict(pair for actor in ACTORS for pair in convert(actor, media))
    require(media == verify_sources(), "Studio image references differ from the recovered manifest")
    used = set()
    for data in targets.values():
        # Include page-local artwork as well as inherited stage settings.
        used.update(v[len(DEST):] for v in strings(data) if v.startswith(DEST))
    require(media == used, f"Unmapped Studio artwork: {media ^ used}")
    for path, data in targets.items():
        if args.write:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes((json.dumps(data, ensure_ascii=False, indent=2) + "\n").encode())
        else:
            require(data == read_json(path), f"Studio and runtime disagree: {path}")
    print(f"Verified {len(targets)} story files and {len(media)} original images")


def strings(data):
    if isinstance(data, str):
        yield data
    elif isinstance(data, (dict, list)):
        for item in data.values() if isinstance(data, dict) else data:
            yield from strings(item)


if __name__ == "__main__":
    main()
