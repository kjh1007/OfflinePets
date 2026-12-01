"""Convert checked-in animated WebP sources to OfflinePets build assets."""
import argparse
import json
import re
from pathlib import Path

from PIL import Image

PETS = ("maltese", "retriever")
ID = re.compile(r"[a-z0-9][a-z0-9_-]{0,63}\Z")
MAX_BYTES = 16 * 1024 * 1024
MAX_FRAMES = 120


def timing(data):
    if len(data) < 12 or data[:4] != b"RIFF" or data[8:12] != b"WEBP":
        raise ValueError("not a WebP RIFF file")
    end = int.from_bytes(data[4:8], "little") + 8
    if end != len(data):
        raise ValueError("invalid RIFF length")
    pos, durations, loops = 12, [], None
    while pos < end:
        if pos + 8 > end:
            raise ValueError("truncated chunk header")
        tag = data[pos:pos + 4]
        size = int.from_bytes(data[pos + 4:pos + 8], "little")
        start = pos + 8
        pos = start + size + (size & 1)
        if pos > end:
            raise ValueError("truncated chunk")
        if tag == b"ANIM":
            if size != 6 or loops is not None:
                raise ValueError("invalid ANIM chunk")
            loops = int.from_bytes(data[start + 4:start + 6], "little")
        elif tag == b"ANMF":
            if size < 16:
                raise ValueError("truncated ANMF chunk")
            durations.append(int.from_bytes(data[start + 12:start + 15], "little"))
    if loops is None or not 2 <= len(durations) <= MAX_FRAMES:
        raise ValueError("expected 2..120 animation frames")
    if any(d <= 0 for d in durations):
        raise ValueError("zero-duration frames are unsupported by the WPF player")
    return durations, loops


def convert(path, dest, width, height, columns, *, allow_transparent_start=False):
    if path.is_symlink() or path.stat().st_size > MAX_BYTES:
        raise ValueError("invalid source file or source exceeds 16 MiB")
    durations, loops = timing(path.read_bytes())
    frames = []
    with Image.open(path) as im:
        if im.format != "WEBP" or im.size != (width, height):
            raise ValueError(f"expected {width}x{height} WebP")
        if im.n_frames != len(durations) or im.info.get("loop") != loops:
            raise ValueError("decoder and RIFF metadata disagree")
        for i, duration in enumerate(durations):
            im.seek(i)
            im.load()
            if im.info.get("duration") != duration:
                raise ValueError(f"frame {i}: decoder and RIFF timing disagree")
            frame = im.convert("RGBA")
            if not frame.getchannel("A").getbbox() and not (allow_transparent_start and i == 0):
                raise ValueError(f"frame {i}: fully transparent")
            frames.append(frame)
    sheet = Image.new("RGBA", (columns * width,
                                ((len(frames) + columns - 1) // columns) * height))
    for i, frame in enumerate(frames):
        sheet.paste(frame, (i % columns * width, i // columns * height))
    dest.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(dest, format="PNG")
    with Image.open(dest) as verify:
        if verify.size != sheet.size or verify.mode != "RGBA":
            raise ValueError("PNG sheet format mismatch")
        for i, frame in enumerate(frames):
            x, y = i % columns * width, i // columns * height
            if verify.crop((x, y, x + width, y + height)).tobytes() != frame.tobytes():
                raise ValueError(f"frame {i}: PNG pixels do not match WebP")
    return durations, loops


def jump_anchors(sheet_path, count):
    # Body-center estimate: ignore transparent pixels and saturated yellow effect lines.
    anchors = []
    with Image.open(sheet_path) as sheet:
        for i in range(count):
            x, y = i % 4 * 360, i // 4 * 360
            frame = sheet.crop((x, y, x + 360, y + 360))
            pixels = frame.load()
            left, top, right, bottom = 360, 360, -1, -1
            for row in range(360):
                for col in range(360):
                    r, g, b, a = pixels[col, row]
                    if a < 128 or (r > 190 and g > 135 and b < 100 and r - b > 100):
                        continue
                    left, top = min(left, col), min(top, row)
                    right, bottom = max(right, col), max(bottom, row)
            anchors.append(None if right < 0 else [round((left + right + 1) / 720, 6),
                                                    round((top + bottom + 1) / 720, 6)])
    first = next((a for a in anchors if a is not None), [0.5, 0.5])
    previous = first
    for i, anchor in enumerate(anchors):
        if anchor is None:
            anchors[i] = previous
        else:
            previous = anchor
    return anchors


def generate(root, output):
    sources = root / "AnimationSources"
    baseline = root / "OfflinePets" / "Assets" / "Clips"
    files = {pet: [] for pet in PETS}
    if sources.exists():
        for path in sorted(sources.rglob("*")):
            if path.is_symlink():
                raise ValueError(f"symlinks are unsupported: {path}")
            if not path.is_file() or path.suffix.lower() != ".webp":
                continue
            parts = path.relative_to(sources).parts
            if len(parts) not in (2, 3) or parts[0] not in PETS or path.suffix != ".webp":
                raise ValueError(f"invalid WebP path: {path}")
            if not ID.fullmatch(path.stem) or (len(parts) == 3 and not ID.fullmatch(parts[1])):
                raise ValueError(f"invalid clip/action ID: {path}")
            files[parts[0]].append((path, parts))
    total = 0
    for pet in PETS:
        manifest = json.loads((baseline / pet / "animations.json").read_text(encoding="utf-8-sig"))
        if (manifest["id"], manifest["formatVersion"], manifest["order"],
                manifest["frameWidth"], manifest["frameHeight"], manifest["columns"]) != (
                pet, 1, "row-major", 360, 360, 4):
            raise ValueError(f"{pet}: unsupported baseline manifest")
        entries = manifest["animations"]
        existing = {entry["id"]: entry for entry in entries}
        if len(existing) != len(entries):
            raise ValueError(f"{pet}: duplicate baseline clip IDs")
        seen = set()
        for path, parts in files[pet]:
            clip = path.stem
            old = existing.get(clip)
            action = parts[1] if len(parts) == 3 else (old["action"] if old else clip)
            if clip in seen:
                raise ValueError(f"{pet}: duplicate source clip {clip}")
            seen.add(clip)
            if old and old["action"] != action:
                raise ValueError(f"{pet}/{clip}: cannot change existing action")
            dest = output / pet / (clip + ".png")
            durations, loops = convert(path, dest, 360, 360, 4,
                                       allow_transparent_start=(clip == "jump" and action == "jump" and len(parts) == 2))
            entry = dict(old or {})
            entry.update(id=clip, action=action, source=path.name, sheet=dest.name,
                         frameCount=len(durations), durationsMs=durations, loopCount=loops)
            if clip == "jump" and action == "jump":
                entry["jumpAnchors"] = jump_anchors(dest, len(durations))
                print(f"{pet}/jump body anchors: {entry['jumpAnchors']}")
            if "airborneLoopStart" in entry and not 0 <= entry["airborneLoopStart"] < len(durations):
                raise ValueError(f"{pet}/{clip}: invalid airborne loop index")
            stationary = entry.get("stationaryFrames", [])
            holds = entry.get("frameHoldsMs", [0] * len(durations))
            if (any(type(i) is not int or not 0 <= i < len(durations) for i in stationary)
                    or len(holds) != len(durations)
                    or any(type(v) is not int or not 0 <= v <= 5000 or (v and i not in stationary)
                           for i, v in enumerate(holds))):
                raise ValueError(f"{pet}/{clip}: invalid movement hold metadata")
            if old:
                entries[entries.index(old)] = entry
            else:
                entries.append(entry)
            total += 1
            print(f"{pet}/{clip}: action={action}, frames={len(durations)}, "
                  f"duration={sum(durations)}ms, loop={loops}")
        folder = output / pet
        folder.mkdir(parents=True, exist_ok=True)
        (folder / "animations.json").write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Converted {total} source(s); existing clips without sources are retained.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--output", type=Path, required=True,
                        help="Overlay directory; CI merges it into the existing Clips folder.")
    args = parser.parse_args()
    generate(args.root, args.output)
