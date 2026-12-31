"""Keep both guides and the bundled gallery synchronized with the tested mod."""
from pathlib import Path
import re
import struct
import unittest
import xml.etree.ElementTree as ET

from build.ci import HOST_VERSION


ROOT = Path(__file__).resolve().parents[2]


class DocumentationTests(unittest.TestCase):
    def test_production_and_proof_target_the_same_host_and_chat_api(self):
        for path in ('Framelet.csproj', 'tests/Framelet.Proof/Framelet.Proof.csproj'):
            with self.subTest(path=path):
                project = ET.parse(ROOT / path)
                self.assertEqual(project.findtext('.//EverywhereHostVersion'), f'[{HOST_VERSION},2.0.0)')
                api, = project.findall('.//EverywhereModDependency[@Include="everywhere.api"]')
                self.assertEqual(api.get('Version'), '[1.2.0,2.0.0-0)')
                self.assertNotEqual(api.get('Optional', 'false').lower(), 'true')

    def test_api_rollout(self):
        for folder in (ROOT, ROOT / 'docs/mod'):
            for suffix in ('', '.zh-Hans'):
                guide = (folder / f'README{suffix}.md').read_text(encoding='utf-8')
                for term in ('1.0.0-canary.20261231.46', '`everywhere.api` 1.2', 'Canary 42', 'Canary 44',
                             '1.7.0', '1.6.0', '1.8.0', '1.4.0', '草稿' if suffix else 'draft'):
                    self.assertIn(term, guide)

    def test_companion_docs(self):
        for suffix in ('', '.zh-Hans'):
            public = (ROOT / f'README{suffix}.md').read_text(encoding='utf-8')
            bundled = (ROOT / f'docs/mod/README{suffix}.md').read_text(encoding='utf-8')
            image = f'docs/examples/chatlet{suffix}.png'
            self.assertIn(image, public)
            self.assertIn('https://github.com/Posyra/chatlet', public)
            for guide in (public, bundled):
                for term in ('1.2', '1.4', 'everywhere.api', '1.0.0-canary.20261231.46', '悬停' if suffix else 'hover'):
                    self.assertIn(term, guide if suffix else guide.lower())
                self.assertIn('clipboard-favorites', guide)
            self.assertIn('遥测' if suffix else 'telemetry', bundled)
            self.assertGreater(min(self.png_size(ROOT / image)), 480)

    def test_local_references(self):
        files = [ROOT / 'README.md', ROOT / 'README.zh-Hans.md', ROOT / 'docs/artwork.md', ROOT / 'docs/releasing.md']
        for path in files:
            guide = path.read_text(encoding='utf-8')
            references = re.findall(r'\]\(([^)]+)\)', guide) + re.findall(r'src(?:set)?="(.*?)"', guide)
            for link in references:
                if link.startswith(('https://', '#')):
                    continue
                with self.subTest(path=path.name, link=link):
                    target = (path.parent / link.split('#')[0]).resolve()
                    self.assertTrue(target.is_relative_to(ROOT) and target.is_file())

    def test_example_pairs(self):
        for lang in ('', '.zh-Hans'):
            readme = (ROOT / f'README{lang}.md').read_text(encoding='utf-8')
            for name in ('F1', 'F2', 'F3', 'Ctrl+Shift+V', 'Shift+F3', '⌘⇧V', 'posyra.framelet'):
                self.assertIn(name, readme)
            self.assertNotIn('Every' + 'Where', readme)
            versions = ET.parse(ROOT / 'Framelet.csproj').findtext('.//EverywhereHostVersion')
            self.assertTrue(versions.endswith(',2.0.0)'))
            self.assertIn('>=' + versions[1:].split(',')[0], readme)
            self.assertIn('<2.0.0', readme)
            extras = ('hover', 'chat-attachments', 'attach-history', 'chat-history-attachments', 'look', 'frame', 'detailed', 'favorites', 'assistants', 'ask-menu', 'ask-empty', 'ask-tab', 'seam', 'margins')
            for name in ('home', 'select', 'editor', 'ask', 'pin', 'clipboard', *extras):
                directory = 'examples' if name in extras else 'images'
                file = f'docs/{directory}/{name}{lang}.png'
                with self.subTest(file=file):
                    self.assertIn(file, readme)
                    w, h = self.png_size(ROOT / file)
                    self.assertGreaterEqual(min(w, h), 350)
                    self.assertGreater(max(w, h), 620)

    def test_live_previews(self):
        for lang in ('', '.zh-Hans'):
            readme = (ROOT / f'README{lang}.md').read_text(encoding='utf-8')
            for name, size in (('scroll', (496, 496)), ('scroll-small', (796, 112)),
                               ('scroll-reader', (912, 678)), ('scroll-overview', (2160, 1440))):
                file = f'docs/examples/{name}{lang}.png'
                with self.subTest(file=file):
                    self.assertIn(file, readme)
                    self.assertEqual(self.png_size(ROOT / file), size)

    def test_interaction_preview(self):
        path = 'docs/examples/walkthrough.zh-Hans.mp4'
        for lang in ('', '.zh-Hans'):
            self.assertIn(path, (ROOT / f'README{lang}.md').read_text(encoding='utf-8'))
        with (ROOT / path).open('rb') as video:
            self.assertEqual(video.read(8)[4:], b'ftyp')
        for file in ('Ask', 'Capture', 'Pin'):
            icon = ET.parse(ROOT / f'Assets/Workspace/{file}.svg').getroot()
            self.assertEqual(icon.get('viewBox'), '0 0 136 112')
            self.assertFalse(any(e.tag.rsplit('}', 1)[-1] in ('script', 'image', 'foreignObject') for e in icon.iter()))

    def test_brand_resources(self):
        icon = ET.parse(ROOT / 'Assets/Icon.svg').getroot()
        self.assertIn('Everywhere', icon.get('aria-label'))
        self.assertFalse(any(node.tag.rsplit('}', 1)[-1] in ('text', 'image', 'script', 'foreignObject') for node in icon.iter()))
        day, night = (self.png_size(ROOT / f'docs/images/intro{suffix}.png') for suffix in ('', '-dark'))
        self.assertEqual(day, night)
        self.assertEqual(day[0], 3 * day[1])

    def test_translated_settings(self):
        def keys(suffix):
            strings = ET.parse(ROOT / f'I18N/Strings{suffix}.resx').findall('data')
            entries = {node.get('name') for node in strings if (node.findtext('value') or '').strip()}
            self.assertEqual(len(entries), len(strings))
            return entries
        en = keys('')
        self.assertEqual(en, keys('.zh-Hans'))
        source = (ROOT / 'Services/FrameletSettings.cs').read_text(encoding='utf-8')
        self.assertFalse(set(re.findall(r'LocaleKey\.(Framelet_\w+)', source)) - en)

    @staticmethod
    def png_size(file):
        with file.open('rb') as stream:
            header = stream.read(24)
        if not header.startswith(b'\x89PNG\r\n\x1a\n') or header[12:16] != b'IHDR':
            raise ValueError(f'Unexpected example format: {file}')
        return struct.unpack('>II', header[16:24])
