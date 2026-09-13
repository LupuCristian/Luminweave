"""Fetch and verify the small CC0 HDR environment used for native storm illumination."""
from pathlib import Path
import hashlib
import json
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / 'src/ForestExpedition/Assets/Resources/ForestSky/overcast_sky.hdr'
URL = 'https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/2k/overcast_soil_puresky_2k.hdr'
SHA256 = '5414e1ac0c35e451d28595b2a2cba05e2ca301fdeb755b0a469408443093dafc'
SIZE = 4568000


def main():
    if TARGET.exists():
        data = TARGET.read_bytes()
    else:
        request = urllib.request.Request(URL, headers={'User-Agent': 'ForestExpeditionAssetFetcher/1.0'})
        with urllib.request.urlopen(request, timeout=45) as response:
            data = response.read(10 * 1024 * 1024 + 1)
    if len(data) != SIZE or hashlib.sha256(data).hexdigest() != SHA256 or not data.startswith(b'#?RADIANCE'):
        raise ValueError('Sky HDR no longer matches the reviewed source size, format or SHA-256.')
    TARGET.parent.mkdir(parents=True, exist_ok=True)
    if not TARGET.exists(): TARGET.write_bytes(data)
    manifest = {
        'title': 'Overcast Soil (Pure Sky)', 'authors': ['Sergej Majboroda', 'Jarod Guest'],
        'license': 'CC0-1.0', 'licenseUrl': 'https://polyhaven.com/license',
        'sourcePage': 'https://polyhaven.com/a/overcast_soil_puresky', 'downloadUrl': URL,
        'sha256': SHA256, 'bytes': SIZE, 'dimensions': [2048, 1024],
        'format': 'Original Radiance RGBE HDR, unchanged',
        'upperHemisphereLux': 4.669881812207848,
        'calibration': 'Sum of linear Rec.709 luminance times cos(theta)*sin(theta)*dTheta*dPhi over the upper equirectangular hemisphere.',
        'verifiedDate': '2026-09-13',
    }
    path = ROOT / 'src/ForestExpedition/Assets/Art/sky-manifest.json'
    serialized = json.dumps(manifest, indent=2) + '\n'
    if not path.exists() or path.read_text(encoding='utf-8') != serialized:
        path.write_text(serialized, encoding='utf-8')
    print(f'Verified overcast sky HDR: {SIZE:,} bytes, {SHA256}')


if __name__ == '__main__': main()
