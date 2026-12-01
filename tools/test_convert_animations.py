import json
import tempfile
import unittest
from pathlib import Path

from PIL import Image

from convert_animations import convert, generate, timing


class AnimationTests(unittest.TestCase):
    def test_overlay_preserves_baseline_and_original_timing(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            out = root / "output"
            for pet in ("maltese", "retriever"):
                folder = root / "OfflinePets" / "Assets" / "Clips" / pet
                folder.mkdir(parents=True)
                manifest = dict(id=pet, formatVersion=1, order="row-major",
                                frameWidth=360, frameHeight=360, columns=4,
                                animations=[dict(id="neutral1", action="neutral",
                                                 sheet="neutral1.png", frameCount=1,
                                                 durationsMs=[100], loopCount=4)])
                (folder / "animations.json").write_text(json.dumps(manifest), encoding="utf-8")
            src = root / "AnimationSources" / "maltese" / "eat"
            src.mkdir(parents=True)
            frames = [Image.new("RGBA", (360, 360), c)
                      for c in ("red", "blue", "green")]
            path = src / "eat2.webp"
            frames[0].save(path, save_all=True, append_images=frames[1:],
                           duration=[80, 135, 700], loop=3, lossless=True)
            self.assertEqual(timing(path.read_bytes()), ([80, 135, 700], 3))
            generate(root, out)
            manifest = json.loads((out / "maltese" / "animations.json").read_text(encoding="utf-8"))
            self.assertEqual([a["id"] for a in manifest["animations"]], ["neutral1", "eat2"])
            entry = manifest["animations"][1]
            self.assertEqual((entry["action"], entry["frameCount"], entry["durationsMs"],
                              entry["loopCount"]), ("eat", 3, [80, 135, 700], 3))
            with Image.open(out / "maltese" / "eat2.png") as sheet:
                self.assertEqual(sheet.size, (1440, 360))
                for i, frame in enumerate(frames):
                    self.assertEqual(sheet.crop((i*360, 0, (i+1)*360, 360)).tobytes(),
                                     frame.tobytes())
            self.assertFalse((out / "maltese" / "neutral1.png").exists())
            self.assertEqual(len(json.loads((out / "retriever" / "animations.json")
                                            .read_text(encoding="utf-8"))["animations"]), 1)
            flat = src.parent / "eat2.webp"
            flat.write_bytes(path.read_bytes())
            with self.assertRaisesRegex(ValueError, "duplicate source"):
                generate(root, out)

    def test_only_explicit_first_transparent_frame(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            path = root / "jump.webp"
            frames = [Image.new("RGBA", (360, 360), c) for c in ("#00000000", "red", "blue")]
            frames[0].save(path, save_all=True, append_images=frames[1:],
                           duration=[100, 80, 1500], loop=4, lossless=True)
            with self.assertRaisesRegex(ValueError, "frame 0: fully transparent"):
                convert(path, root / "out.png", 360, 360, 4)
            self.assertEqual(convert(path, root / "out.png", 360, 360, 4,
                                     allow_transparent_start=True), ([100, 80, 1500], 4))
            frames = [Image.new("RGBA", (360, 360), c) for c in ("red", "#00000000", "blue")]
            frames[0].save(path, save_all=True, append_images=frames[1:],
                           duration=[100, 80, 1500], loop=4, lossless=True)
            with self.assertRaisesRegex(ValueError, "frame 1: fully transparent"):
                convert(path, root / "out.png", 360, 360, 4, allow_transparent_start=True)

    def test_bad_riff(self):
        with self.assertRaises(ValueError):
            timing(b"not a webp")


if __name__ == "__main__":
    unittest.main()
