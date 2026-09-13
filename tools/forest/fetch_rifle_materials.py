"""Fetch pinned CC0 photographed wood maps for the rifle's existing material names."""
from pathlib import Path
import hashlib
import json
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / 'tools/forest/.cache/rifle-wood'
ART = ROOT / 'src/ForestExpedition/Assets/Art'
MAPS = [
    ('albedo', 'col', 1390656, '61dfb743d7f6364ac328f697f8e5707f66cb4c1f576e93d516db6ba47db5ec47'),
    ('normal', 'nor_gl', 810317, 'ed173765ea09b3f19ddb2ab71e8d205815b980263c3dcb71695c13f704663514'),
    ('roughness', 'rough', 516076, '0e8cd8d6f16e7a05278ed45f11b51fb6e5d227e71c71d5a556f1a939d513694d'),
]


def main():
    CACHE.mkdir(parents=True, exist_ok=True)
    entries = []
    for suffix, source_suffix, size, expected in MAPS:
        url = f'https://dl.polyhaven.org/file/ph-assets/Textures/png/1k/fine_grained_wood/fine_grained_wood_{source_suffix}_1k.png'
        cached = CACHE / f'{source_suffix}.png'
        if cached.exists():
            data = cached.read_bytes()
        else:
            request = urllib.request.Request(url, headers={'User-Agent': 'ForestExpedition/1.0'})
            with urllib.request.urlopen(request, timeout=30) as response:
                data = response.read(2 * 1024 * 1024 + 1)
        if len(data) != size or hashlib.sha256(data).hexdigest() != expected:
            raise ValueError(f'Photographed rifle wood source changed: {source_suffix}')
        if not cached.exists(): cached.write_bytes(data)
        target = ART / 'Textures' / f'rifle_wood_{suffix}.png'
        if not target.exists() or hashlib.sha256(target.read_bytes()).hexdigest() != expected:
            target.write_bytes(data)
        entries.append({'file': target.name, 'url': url, 'bytes': size, 'sha256': expected})
        print(f'Verified {target.name}: {size:,} bytes')
    report = {'title': 'Fine Grained Wood', 'author': 'Rob Tuytel', 'license': 'CC0-1.0',
        'licenseUrl': 'https://polyhaven.com/license', 'sourcePage': 'https://polyhaven.com/a/fine_grained_wood',
        'resolution': [1024, 1024], 'sourceCoverageMetres': .6,
        'format': 'Original PNGs unchanged; sRGB albedo and linear OpenGL normal/roughness',
        'files': entries}
    path = ART / 'rifle-material-manifest.json'
    serialized = json.dumps(report, indent=2) + '\n'
    if not path.exists() or path.read_text(encoding='utf-8') != serialized:
        path.write_text(serialized, encoding='utf-8')


if __name__ == '__main__': main()
