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

The approved design and implementation plan live under `docs/superpowers/`.
