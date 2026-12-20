"""Check the published language set without requiring WPF or a connected Pi."""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
LOCALES = ("", ".ko", ".zh-CN", ".ja")


@unittest.skipUnless((ROOT/"desktop").is_dir(), "Pi archive excludes desktop and documentation assets")
class LocalizationTests(unittest.TestCase):
    def test_resources(self):
        directory = ROOT / "desktop" / "Localization"
        for suffix in LOCALES:
            path = directory / f"Strings{suffix}.resx"
            data = ET.parse(path).findall("data")
            keys = {}
            for entry in data:
                name = entry.attrib["name"]
                self.assertNotIn(name, keys, path)
                value = entry.findtext("value")
                self.assertTrue(value.strip(), (path, name))
                keys[name] = sorted(re.findall(r"\{\d+\}", value))
            if not suffix:
                reference = keys
            self.assertEqual(reference, keys, path)

        for path in (ROOT / "desktop").rglob("*"):
            if path.suffix not in (".cs", ".xaml") or "obj" in path.parts:
                continue
            source = path.read_text(encoding="utf-8")
            for key in re.findall(r'(?:\{local:Translate |T\(")(\w+)', source):
                self.assertIn(key, reference, path)

    def test_readmes(self):
        readmes = {(ROOT / "docs/readme" if suffix else ROOT) / f"README{suffix}.md"
                   for suffix in LOCALES}
        reference = (ROOT / "README.md").read_text(encoding="utf-8")
        for path in readmes:
            doc = path.read_text(encoding="utf-8")
            self.assertEqual(re.findall(r'```.*?```', reference, re.S),
                             re.findall(r'```.*?```', doc, re.S), path)
            # GitHub omits the period after a step number in heading anchors.
            headings = {line.lower().replace(".", "").replace(" ", "-") for line in
                        re.findall(r"^#+ (.+)$", doc, re.M)}
            links = re.findall(r'(?:href="|src="|\]\()([^")]+)', doc)
            targets = set()
            for link in links:
                if link.startswith("#"):
                    self.assertIn(link[1:], headings, path)
                elif not link.startswith("https://"):
                    target = (path.parent / link).resolve()
                    self.assertTrue(target.exists(), (path, link))
                    targets.add(target)
            for other in readmes - {path}:
                self.assertIn(other, targets, path)
            self.assertIn(ROOT / "LICENSE", targets, path)
            self.assertNotIn(ROOT / "IMPLEMENTATION_PLAN.md", targets, path)
