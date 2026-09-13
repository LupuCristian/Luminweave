# Storm sky and illumination

The native environment uses [Overcast Soil (Pure Sky)](https://polyhaven.com/a/overcast_soil_puresky),
photographed by Sergej Majboroda and edited by Jarod Guest. Poly Haven explicitly
releases this HDRI under [CC0](https://polyhaven.com/license), including commercial
use, modification and redistribution.

`Resources/ForestSky/overcast_sky.hdr` is the original, unchanged 2048 × 1024
Radiance HDR download (4,568,000 bytes). `sky-manifest.json` pins its URL, hash,
authors and calibration. Verify or reproduce it with:

```powershell
python tools/forest/fetch_sky.py
```

Unity imports the equirectangular HDR as a mipmapped HDR cubemap. HDRP uses that
same environment for visible sky, ambient diffuse light and rough reflections,
so wet surfaces and dark metallic objects receive a coherent surrounding light
field. Slow native HDRI distortion animates the sky texture; these background
clouds are photographed and distorted, not simulated volumetric clouds. Fog,
rain, water and lightning remain native runtime effects.

The source's upper-hemisphere illuminance was numerically integrated from its
linear RGB pixels using Rec.709 luminance and cosine-weighted spherical pixel
areas: 4.669881812 source lux. Runtime HDRP Lux mode scales this measured value to
the configured environment intensity (`--sky-lux`, also `play.ps1 -SkyLux`). This
avoids treating a photographic HDR's arbitrary capture exposure as a calibrated
world brightness. The source is not represented as a night photograph; game
exposure, environment intensity and color grading create the darker atmosphere.

The sky's ambient/reflection cache updates every four seconds. Per-frame cloud
density changes previously invalidated HDRP's sky hash and forced continuous
environment refreshes; those changes were removed. Gusts still drive local rain,
wind, sound and fog without changing the sky cache key.
