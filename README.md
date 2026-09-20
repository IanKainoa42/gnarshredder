# GnarShredder Wave Lab

GnarShredder is a physics-first virtual wave pool for recent Mac, iPhone, and iPad hardware. The first milestone is a standalone Wave Lab for validating shoaling, refraction, breaking, whitewater, and re-forming before the surfer and board are added.

## Toolchain

- Unity `6000.3.22f1` for Apple silicon
- Universal Render Pipeline
- Metal compute shaders
- Xcode `26.6` for iOS builds

The Unity project is in `Game/`. Run EditMode tests from the repository root:

```bash
./scripts/unity_test.sh editmode
```

PlayMode tests use the same wrapper:

```bash
./scripts/unity_test.sh playmode
```

Build the standalone Apple Silicon app or the iOS Xcode project with the pinned
Unity editor:

```bash
./scripts/build_mac.sh
./scripts/build_ios.sh
DEVELOPER_DIR=/Applications/Xcode-26.6.0.app/Contents/Developer \
  xcodebuild -project Builds/iOS/Unity-iPhone.xcodeproj \
  -scheme Unity-iPhone -configuration Release \
  -destination 'generic/platform=iOS' CODE_SIGNING_ALLOWED=NO build
```

The regression catalog covers still water, shoaling, plane-beach and submerged-
shelf breaking, oblique point refraction, symmetry, repeated groups, parameter
extremes, and forced faults. The two committed reference fixtures identify the
source paper and the exact figure locator; their gauge series are kept separate
from solver-generated expectations so later validation can compare them without
silently calibrating to this implementation. The physical model reference is
Madsen, Sørensen, and Schäffer, *Surf zone dynamics simulated by a Boussinesq
type model. Part I* (Coastal Engineering 32, 255–287, 1997),
[doi:10.1016/S0378-3839(97)00028-8](https://doi.org/10.1016/S0378-3839(97)00028-8).

The approved design and implementation plan live under `docs/superpowers/`.

### Idealized location presets

Wave Lab includes **Mavericks** and **Nazaré** with fixed analytic seabeds,
location-specific lab swell defaults and surfing orientation. These are **not
surveyed recreations** or predictions of real conditions. Select them in the Wave
Lab HUD; see [geometry, defaults and validation](docs/validation/mavericks-nazare.md).
