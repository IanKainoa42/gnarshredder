# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

GnarShredder Wave Lab — a physics-first virtual wave pool (Unity 6, URP, Metal compute) for Apple-silicon Macs and iOS/iPadOS. This milestone validates shoaling, refraction, breaking, whitewater, and re-forming waves. It deliberately contains **no surfer, board, scoring, or gameplay** — do not start board/surfer work until the milestone exit gates in `docs/superpowers/specs/2026-08-28-wave-lab-design.md` pass.

The approved design spec and task-by-task implementation plan live in `docs/superpowers/specs/` and `docs/superpowers/plans/`. Read them before making simulation changes; the spec's acceptance gates (conservation < 0.5%, left/right point mirror within 5%, reference-flume match within 10%, no breaker flicker) are the definition of done.

This checkout is a git worktree (branch `codex/wave-lab`); the main repo is at `~/Documents/ChatGPT/gnarshredder`, remote `IanKainoa42/gnarshredder` (private).

App Store Connect: app **GnarShredder**, app id `6806637089`, bundle id `com.ianrichardson.gnarshredder` (universal), SKU `gnarshredder`, platforms iOS + macOS.

Game Center: enabled in ASC; leaderboard design in `docs/superpowers/specs/2026-09-15-game-center-leaderboards-design.md`.

## Commands

Toolchain is pinned: Unity `6000.3.22f1` at `/Applications/Unity/Hub/Editor/6000.3.22f1/`, Xcode `27.0` (`/Applications/Xcode.app`). Batchmode runs fail if the Unity editor already has `Game/` open (Library lock).

```bash
./scripts/unity_test.sh editmode    # EditMode tests → TestResults/editmode.xml + .log
./scripts/unity_test.sh playmode    # PlayMode tests (need GPU/Metal) → TestResults/playmode.xml
./scripts/build_mac.sh              # → Game/Builds/macOS/GnarShredder Wave Lab.app
./scripts/build_ios.sh              # → Game/Builds/iOS Xcode project (device SDK)
./scripts/build_ios.sh --simulator  # → Game/Builds/iOS-Simulator Xcode project (simulator SDK)
```

Single test class/method (the wrapper doesn't expose filtering — call Unity directly):

```bash
/Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity -batchmode \
  -projectPath Game -runTests -testPlatform editmode \
  -testFilter 'GnarShredder.WaveLab.Tests.BreakerClassifierTests' \
  -testResults TestResults/filtered.xml -logFile TestResults/filtered.log
```

Compile the exported iOS project (Xcode 27.0 lives at `/Applications/Xcode.app`; the old `Xcode-26.6.0.app` path is gone, and `xcrun` aborts if `DEVELOPER_DIR` points at a missing path):

```bash
xcodebuild -project Game/Builds/iOS/Unity-iPhone.xcodeproj -scheme Unity-iPhone \
  -configuration Release -destination 'generic/platform=iOS' CODE_SIGNING_ALLOWED=NO build
```

Simulator: export with `--simulator`, then build the `Game/Builds/iOS-Simulator` project with `-destination 'id=<booted simulator udid>'` and `xcrun simctl install`/`launch` the `.app` from derived data. The Unity Xcode project is single-SDK, so the device export never compiles for a simulator.

## Architecture

All source is under `Game/Assets/GnarShredder/WaveLab/` (asmdefs: `GnarShredder.WaveLab.Runtime`, `.EditModeTests`, `.PlayModeTests`). The plan doc has a per-file map.

**Simulation tick is a strict one-way pipeline** — each system owns its data, and later stages only read earlier ones:

1. `Bathymetry/` — immutable analytic depth presets (BeachBreak, RightPoint, mirrored LeftPoint).
2. `Forcing/WaveMaker` — deterministic directional wave-group boundary + `ConservationLedger` (volume/energy in/out accounting that regression gates check).
3. `Solver/GpuNearshoreSolver` — dispatches `WaveSolver.compute` (flux/update/dispersion/sponge/fault kernels): Boussinesq-style dispersive propagation that hands breaking cells to shock-capturing shallow-water behavior. Owns the fixed public clock with CFL-chosen deterministic substeps.
4. `Breaking/BreakerSystem` + `Breaker.compute` — tracked breaker lifecycle (Onset→Active→Collapsing→Bore→Dissipated), roller energy, whitewater. `BreakerClassifier` is the CPU reference implementation the GPU must match — EditMode tests exercise it; keep the two in sync.
5. `Crest/CrestSheetSystem` — localized overturning-lip particle sheets, physical state coupled back into the bore.
6. `Query/WaterQueryService` — the **only** interface future gameplay may consume. Samples immutable `WaveFieldSnapshot`s.
7. `Rendering/WaterSurfaceRenderer` + `Diagnostics/` — consume completed snapshots only.

**Invariants that shape every change:**

- Simulation state is the source of truth. Renderer displacement/foam textures are never physics inputs; nothing downstream may mutate solver state.
- Determinism: fixed public clock, seeded wave maker, no wall-clock/random in the sim path. Repeated runs must match within float tolerance.
- Numerical safety: wet/dry via `GpuNearshoreSolver.DryDepth` (never negative depth into sqrt), non-finite values reduce into a fault buffer (`SolverFault`) instead of full GPU readback; faults pause the sim preserving the last valid snapshot.
- **Shader stripping follows the editor's *active* build target, not the player being built.** The 2026-09-02 "no surfer / no poles" on both iPhone and iPad (seven reports) was `Universal Render Pipeline/Lit` `ForwardLit` stripped to zero variants because the iOS export ran while Standalone was active: URP strips against the active target's quality levels, and the Mobile quality level (Forward) is excluded from Standalone while the PC level is Forward+, so no variant survived. Water has its own keyword-free shader, so only the surfer, board and gauge poles vanished. `WaveLabBuild` now switches the active target before `BuildPlayer`, and `Editor/SurferShaderGuard` fails any build where that pass keeps zero variants — keep both.
- CPU/GPU pairs: `BreakerInputs`/`BreakerClassifier` (C#) mirror `Breaker.compute`; changing thresholds or math on one side requires the other.

**The scene is generated, not hand-edited.** `Editor/WaveLabSceneBuilder` (menu: GnarShredder → Wave Lab → Build Scene) rebuilds `Scenes/WaveLab.unity` deterministically; `WaveLabController` wires solver/renderer/HUD/camera at runtime from serialized settings. Change scene content in the builder, then regenerate.

## Tests

- EditMode = pure C#/CPU logic (bathymetry, wave maker, classifier, core types). PlayMode = GPU compute paths, needs a Metal device.
- `WaveRegressionRunner` defines the required scenario catalog (StillWaterFlat … ForcedFault); PlayMode `WaveRegressionTests` enforce it.
- `Tests/Fixtures/*.json` are digitized published wave-flume references (Madsen/Sørensen/Schäffer 1997), with figure locators. Reference gauge series are kept separate from solver-generated expectations **on purpose** — never regenerate or calibrate the reference data from this solver's output.
