# GnarShredder Wave Lab Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a deterministic, bathymetry-driven Wave Lab that generates convincing beach-break and point-break waves with localized overturning crests on recent Macs and iPhones/iPads.

**Architecture:** Unity owns presentation and platform delivery, while focused C# modules own deterministic parameters, bathymetry, boundary forcing, breaker lifecycles, and regression metrics. A Metal compute pipeline advances a two-horizontal-dimensional nearshore field, applies a weakly dispersive correction before breaking, switches breaking cells to shock-capturing shallow-water behavior, and emits localized crest sheets. Rendering and UI consume immutable simulation snapshots and never feed physics.

**Tech Stack:** Unity 6000.3.22f1 LTS (Apple-silicon editor), Universal Render Pipeline, C# 9, HLSL compute shaders compiled to Metal, Unity Test Framework, UI Toolkit, Xcode 26.6.

**Spec:** `docs/superpowers/specs/2026-08-28-wave-lab-design.md`

## Global Constraints

- Targets are recent Apple-silicon Macs and recent iPhones/iPads.
- Use one Unity project and one simulation implementation for macOS and iOS/iPadOS.
- Wave behavior has priority over photorealistic rendering.
- Wave Lab contains no surfer, board, scoring, competition, multiplayer, trick system, weather, player-authored bathymetry, or progression.
- Initial presets are Beach Break, Right Point, and mirrored Left Point.
- The water source of truth is the simulation state; renderer displacement and foam textures are never physics inputs.
- Presentation targets 60 FPS; the solver uses a fixed public clock with deterministic stability substeps.
- A failed stability, conservation, or non-finite gate pauses and preserves the last valid snapshot.
- Do not start board or surfer work until the Wave Lab milestone exit gates pass.

## File Structure

The Unity project lives in `Game/` so repository documentation remains outside Unity-generated folders.

```text
Game/
  Assets/GnarShredder/WaveLab/
    Editor/
      WaveLabBuild.cs                  # repeatable macOS/iOS builds
      WaveLabSceneBuilder.cs           # deterministic scene and asset generation
    Runtime/
      Core/
        WaveGridDescriptor.cs          # domain dimensions and coordinate transforms
        WaveSimulationSettings.cs      # validated user-facing simulation parameters
        SimulationClock.cs             # fixed public tick and deterministic substeps
        WaveFieldSnapshot.cs            # immutable completed GPU state handles
        WaveSample.cs                   # stable water-query return value
      Bathymetry/
        BathymetryPresetKind.cs         # BeachBreak, RightPoint, LeftPoint
        BathymetryField.cs              # immutable CPU depth grid
        BathymetryGenerator.cs          # analytic preset generation
      Forcing/
        DispersionRelation.cs           # solves omega^2 = g k tanh(k d)
        WaveBoundarySample.cs           # elevation and normal-velocity boundary value
        WaveMaker.cs                    # deterministic directional wave-group boundary
        ConservationLedger.cs           # injected, removed, and domain volume accounting
      Solver/
        GpuWaveState.cs                 # RenderTexture ownership and ping-pong lifecycle
        GpuNearshoreSolver.cs           # compute dispatch and snapshot publication
        WaveSolver.compute              # flux, update, dispersion, wet/dry, sponge kernels
        SolverFault.cs                  # compact failure record
      Breaking/
        BreakerPhase.cs                 # None, Onset, Active, Collapsing, Bore, Dissipated
        BreakerInputs.cs                # onset metrics shared by CPU and GPU tests
        BreakerCellState.cs             # phase, age, direction, and roller energy
        BreakerParameters.cs            # one packed set of lifecycle thresholds
        BreakerClassifier.cs            # CPU reference onset and hysteresis rules
        BreakerSystem.cs                # GPU breaker lifecycle and roller state
        Breaker.compute                 # detection, state transitions, energy decay
      Crest/
        CrestSheetSystem.cs             # buffer ownership and procedural draw dispatch
        CrestSheet.compute              # crest emission, advection, impact, absorption
        CrestSheet.shader               # procedural crest-sheet rendering
      Query/
        WaterQueryService.cs            # physics-only sample requests from solver fields
      Rendering/
        WaterSurfaceRenderer.cs         # tiled surface mesh and immutable snapshot binding
        WaterSurface.shader             # height, normal, color, and foam visualization
      Diagnostics/
        WaveMetrics.cs                  # conservation, break, peel, timing, and fault metrics
        WaveDiagnostics.cs              # overlay and capture controller
        WaveRegressionRunner.cs         # deterministic scene runner and JSON result writer
      UI/
        WaveLabController.cs            # preset/settings/reset orchestration
        WaveLabCamera.cs                # overview, shore, side, overhead, follow-crest views
        WaveLabHUD.uxml                 # Wave Lab controls and readouts
        WaveLabHUD.uss                  # touch-safe layout
        WaveLabHUD.cs                   # UI binding without solver ownership
    Scenes/WaveLab.unity
    Tests/EditMode/
    Tests/PlayMode/
    Tests/Fixtures/
      plane-beach-reference.json        # versioned published-flume comparison case
      submerged-shelf-reference.json    # versioned published-flume comparison case
  Packages/manifest.json
  ProjectSettings/ProjectVersion.txt
scripts/
  unity_test.sh                         # edit/play test entry point
  build_mac.sh                          # macOS build wrapper
  build_ios.sh                          # iOS Xcode-project wrapper
```

---

### Task 1: Pin the Toolchain and Create the Unity Project Shell

**Files:**
- Create: `.gitignore`
- Create: `README.md`
- Create: `Game/` through Unity 6000.3.22f1 URP project creation
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/GnarShredder.WaveLab.Runtime.asmdef`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/EditMode/GnarShredder.WaveLab.EditModeTests.asmdef`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/GnarShredder.WaveLab.PlayModeTests.asmdef`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/EditMode/ProjectBootTests.cs`
- Create: `scripts/unity_test.sh`
- Modify: `docs/superpowers/specs/2026-08-28-wave-lab-design.md`

**Interfaces:**
- Consumes: Unity 6000.3.22f1 ARM64 editor, iOS Build Support, Xcode 26.6.
- Produces: a compilable URP project at `Game/` and a command-line test entry point used by every later task.

- [x] **Step 1: Install and verify the exact editor**

Install Unity Hub, Unity 6000.3.22f1 for macOS ARM64, and its iOS Build Support module. Verify the executable rather than trusting Hub state:

```bash
test -x /Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity
/Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity -version
```

Expected: the executable exists and prints `6000.3.22f1`.

- [x] **Step 2: Create the URP project and assembly boundaries**

Create a Universal 3D project named `GnarShredder` at `Game/`. Set Company Name to `Ian Richardson`, Product Name to `GnarShredder Wave Lab`, bundle identifier to `com.ianrichardson.gnarshredder`, color space to Linear, graphics API to Metal only, and target architectures to Apple silicon for macOS and ARM64 for iOS.

The runtime assembly definition is:

```json
{
  "name": "GnarShredder.WaveLab.Runtime",
  "rootNamespace": "GnarShredder.WaveLab",
  "autoReferenced": true,
  "overrideReferences": false
}
```

The EditMode test assembly references runtime and test assemblies:

```json
{
  "name": "GnarShredder.WaveLab.EditModeTests",
  "rootNamespace": "GnarShredder.WaveLab.Tests",
  "references": ["GnarShredder.WaveLab.Runtime"],
  "optionalUnityReferences": ["TestAssemblies"],
  "includePlatforms": ["Editor"]
}
```

- [x] **Step 3: Write the failing project boot test**

```csharp
using NUnit.Framework;
using UnityEngine;

namespace GnarShredder.WaveLab.Tests
{
    public sealed class ProjectBootTests
    {
        [Test]
        public void ComputeShadersAreAvailableOnTheDevelopmentMac()
        {
            Assert.That(SystemInfo.supportsComputeShaders, Is.True);
            Assert.That(SystemInfo.graphicsDeviceType.ToString(), Does.Contain("Metal"));
        }
    }
}
```

- [x] **Step 4: Add the repeatable test wrapper and run it**

`scripts/unity_test.sh` resolves the pinned editor and accepts `editmode` or `playmode`:

```bash
#!/bin/zsh
set -euo pipefail
unity_bin=/Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity
mode=${1:-editmode}
mkdir -p TestResults
"$unity_bin" -batchmode -projectPath "$PWD/Game" \
  -runTests -testPlatform "$mode" \
  -testResults "$PWD/TestResults/${mode}.xml" \
  -logFile "$PWD/TestResults/${mode}.log"
```

Do not pass `-quit`: Unity Test Framework 1.6.0 explicitly exits after the run and rejects `-quit` because it can terminate before tests execute. Omit `-nographics` for the Metal capability boot test so Unity initializes the real development GPU.

Run: `chmod +x scripts/unity_test.sh && ./scripts/unity_test.sh editmode`

Expected: `ProjectBootTests` passes and `TestResults/editmode.xml` reports zero failures.

- [x] **Step 5: Commit the project shell**

```bash
git add .gitignore README.md Game scripts/unity_test.sh docs/superpowers/specs/2026-08-28-wave-lab-design.md
git commit -m "chore: scaffold Unity Wave Lab project"
```

### Task 2: Define Deterministic Simulation Types and Clock

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Core/WaveGridDescriptor.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Core/WaveSimulationSettings.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Core/SimulationClock.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Core/WaveSample.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Core/WaveFieldSnapshot.cs`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/EditMode/CoreTypesTests.cs`

**Interfaces:**
- Consumes: Unity `Vector2`, `Vector3`, `RenderTexture`.
- Produces: `WaveGridDescriptor.WorldToCell(Vector2)`, `WaveSimulationSettings.Validated()`, `SimulationClock.Advance(float, float)`, and immutable `WaveSample`/`WaveFieldSnapshot` values.

- [x] **Step 1: Write failing validation and clock tests**

```csharp
[Test]
public void SettingsClampToApprovedWaveLabRange()
{
    var settings = new WaveSimulationSettings(-2f, 99f, 180f, 20f, -1f);
    var valid = settings.Validated();
    Assert.That(valid.SwellHeight, Is.EqualTo(0.1f));
    Assert.That(valid.SwellPeriod, Is.EqualTo(20f));
    Assert.That(valid.DirectionDegrees, Is.EqualTo(45f));
    Assert.That(valid.Tide, Is.EqualTo(3f));
    Assert.That(valid.GroupInterval, Is.EqualTo(1f));
}

[Test]
public void ClockUsesWholePublicTicksAndReportsRemainder()
{
    var clock = new SimulationClock(1f / 60f);
    var ticks = clock.Advance(0.05f, 1f);
    Assert.That(ticks, Is.EqualTo(3));
    Assert.That(clock.Tick, Is.EqualTo(3));
}
```

Approved ranges are height `0.1...3.0 m`, period `2...20 s`, direction `-45...45 degrees`, tide `-1...3 m`, and group interval `1...60 s`.

- [x] **Step 2: Run the tests and verify failure**

Run: `./scripts/unity_test.sh editmode`

Expected: compile failure because the core types do not exist.

- [x] **Step 3: Implement immutable values and deterministic clock**

Use a serializable value type with one validating constructor path:

```csharp
[System.Serializable]
public readonly struct WaveSimulationSettings
{
    public readonly float SwellHeight;
    public readonly float SwellPeriod;
    public readonly float DirectionDegrees;
    public readonly float Tide;
    public readonly float GroupInterval;

    public WaveSimulationSettings(float height, float period, float direction, float tide, float interval)
    {
        SwellHeight = height;
        SwellPeriod = period;
        DirectionDegrees = direction;
        Tide = tide;
        GroupInterval = interval;
    }

    public WaveSimulationSettings Validated() => new(
        Mathf.Clamp(SwellHeight, 0.1f, 3f),
        Mathf.Clamp(SwellPeriod, 2f, 20f),
        Mathf.Clamp(DirectionDegrees, -45f, 45f),
        Mathf.Clamp(Tide, -1f, 3f),
        Mathf.Clamp(GroupInterval, 1f, 60f));
}
```

`SimulationClock` accumulates scaled real time, emits only whole fixed ticks, caps catch-up at eight public ticks per frame, and leaves unconsumed time in its accumulator.

- [x] **Step 4: Run EditMode tests**

Run: `./scripts/unity_test.sh editmode`

Expected: all core type tests pass.

- [x] **Step 5: Commit deterministic core types**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Core Game/Assets/GnarShredder/WaveLab/Tests/EditMode/CoreTypesTests.cs
git commit -m "feat: add deterministic wave simulation core"
```

### Task 3: Generate Beach and Mirrored Point Bathymetry

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Bathymetry/BathymetryPresetKind.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Bathymetry/BathymetryField.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Bathymetry/BathymetryGenerator.cs`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/EditMode/BathymetryTests.cs`

**Interfaces:**
- Consumes: `WaveGridDescriptor`.
- Produces: `BathymetryGenerator.Generate(BathymetryPresetKind, WaveGridDescriptor) -> BathymetryField`, whose `DepthAt(int x, int z)` is positive offshore and approaches the wet/dry threshold at shore.

- [x] **Step 1: Write failing bathymetry invariants**

```csharp
[Test]
public void PointBreaksAreExactMirrors()
{
    var grid = new WaveGridDescriptor(129, 257, new Vector2(160f, 320f));
    var right = BathymetryGenerator.Generate(BathymetryPresetKind.RightPoint, grid);
    var left = BathymetryGenerator.Generate(BathymetryPresetKind.LeftPoint, grid);
    for (var z = 0; z < grid.Height; z++)
        for (var x = 0; x < grid.Width; x++)
            Assert.That(left.DepthAt(x, z), Is.EqualTo(right.DepthAt(grid.Width - 1 - x, z)).Within(1e-6f));
}

[Test]
public void BeachBreakHasSandbarAndTwoChannels()
{
    var grid = new WaveGridDescriptor(129, 257, new Vector2(160f, 320f));
    var beach = BathymetryGenerator.Generate(BathymetryPresetKind.BeachBreak, grid);
    var barZ = Mathf.RoundToInt((grid.Height - 1) * 0.62f);
    Assert.That(beach.DepthAt(grid.Width / 2, barZ), Is.LessThan(beach.DepthAt(grid.Width / 4, barZ)));
    Assert.That(beach.DepthAt(grid.Width / 2, 0), Is.GreaterThan(5f));
}
```

- [x] **Step 2: Verify tests fail**

Run: `./scripts/unity_test.sh editmode`

Expected: compile failure for missing bathymetry types.

- [x] **Step 3: Implement analytic presets**

Use normalized alongshore `x in [-1,1]` and cross-shore `z in [0,1]`. The base beach depth is `max(0.02, 7 * (1 - smoothstep(0.08, 0.98, z)))`. Beach Break subtracts a `1.2 m` Gaussian sandbar centered at `z=0.62`, narrows it around `x=0`, and adds deeper channels centered at `x=+-0.68`. Right Point shifts the shallow contour shoreward by `0.32 * smoothstep(-0.9, 0.8, x)`; Left Point calls the same formula with `-x`.

Keep `BathymetryField` immutable by cloning input depth arrays in its constructor and exposing only indexed reads plus a `CopyDepths()` method for GPU upload.

- [x] **Step 4: Run bathymetry tests**

Run: `./scripts/unity_test.sh editmode`

Expected: mirror, positive-depth, beach-slope, sandbar, and channel tests pass.

- [x] **Step 5: Commit bathymetry presets**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Bathymetry Game/Assets/GnarShredder/WaveLab/Tests/EditMode/BathymetryTests.cs
git commit -m "feat: add beach and point bathymetry presets"
```

### Task 4: Add Directional Wave Forcing and a Conservation Ledger

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Forcing/DispersionRelation.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Forcing/WaveBoundarySample.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Forcing/WaveMaker.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Forcing/ConservationLedger.cs`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/EditMode/WaveMakerTests.cs`

**Interfaces:**
- Consumes: validated `WaveSimulationSettings`, offshore depth, alongshore world coordinate, simulation time.
- Produces: `WaveMaker.Sample(float alongshore, double time) -> WaveBoundarySample` and `ConservationLedger.RelativeError(double domainVolume)`.

- [x] **Step 1: Write failing dispersion and forcing tests**

```csharp
[Test]
public void DispersionSolverSatisfiesGravityWaveEquation()
{
    var k = DispersionRelation.SolveWaveNumber(8f, 7f);
    var omega = 2f * Mathf.PI / 8f;
    Assert.That(omega * omega, Is.EqualTo(9.80665f * k * Mathf.Tanh(k * 7f)).Within(1e-5f));
}

[Test]
public void SameSeedAndTickProduceSameBoundary()
{
    var settings = new WaveSimulationSettings(1.5f, 8f, 20f, 0f, 12f).Validated();
    var first = new WaveMaker(settings, 7f, 42).Sample(15f, 123.0);
    var second = new WaveMaker(settings, 7f, 42).Sample(15f, 123.0);
    Assert.That(second.SurfaceElevation, Is.EqualTo(first.SurfaceElevation));
    Assert.That(second.NormalVelocity, Is.EqualTo(first.NormalVelocity));
}
```

- [x] **Step 2: Verify tests fail**

Run: `./scripts/unity_test.sh editmode`

Expected: compile failure for missing forcing types.

- [x] **Step 3: Implement the boundary model**

Solve `omega^2 = g k tanh(k depth)` with eight Newton iterations starting from `omega^2/g`. Use phase `k * sin(direction) * alongshore - omega * time`. Apply a raised-cosine group envelope that ramps over one wave period, remains at one until one period before `GroupInterval`, and ramps down during the final period. Return surface elevation `0.5 * height * envelope * cos(phase)` and the depth-averaged normal velocity from linear wave theory, `a * omega / (k * depth)` (the solver's velocity is depth-averaged; the surface value `a * omega * coth(k * depth)` over-generated by 15-25% at the basin's k*depth of about one).

`ConservationLedger` records boundary inflow, sponge-layer outflow, shoreline outflow, and measured domain volume as doubles. Relative error is `abs(current - initial - inflow + outflow) / max(abs(inflow), initial, 1)`.

- [x] **Step 4: Run forcing tests**

Run: `./scripts/unity_test.sh editmode`

Expected: dispersion residual, amplitude, envelope continuity, direction phase, determinism, and ledger sign tests pass.

- [x] **Step 5: Commit wave forcing**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Forcing Game/Assets/GnarShredder/WaveLab/Tests/EditMode/WaveMakerTests.cs
git commit -m "feat: add directional wave maker"
```

### Task 5: Build the GPU Nearshore Solver

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Solver/GpuWaveState.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Solver/GpuNearshoreSolver.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Solver/SolverFault.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Solver/WaveSolver.compute`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/NearshoreSolverTests.cs`

**Interfaces:**
- Consumes: `BathymetryField`, `WaveSimulationSettings`, `WaveMaker`, and one fixed public tick.
- Produces: `GpuNearshoreSolver.Step()` and immutable `WaveFieldSnapshot` handles for depth, momentum, surface, breaker state, roller energy, and fault buffer.

- [x] **Step 1: Write failing PlayMode still-water and propagation tests**

```csharp
[UnityTest]
public IEnumerator StillWaterRemainsAtRestForSixHundredTicks()
{
    using var fixture = WaveSolverFixture.CreateFlat(width: 64, height: 128, depth: 5f);
    for (var i = 0; i < 600; i++) fixture.Solver.Step();
    yield return fixture.Readback();
    Assert.That(fixture.MaxSurfaceError, Is.LessThan(1e-5f));
    Assert.That(fixture.MaxSpeed, Is.LessThan(1e-5f));
    Assert.That(fixture.Fault.Code, Is.EqualTo(SolverFaultCode.None));
}
```

Add a second test that injects an `8 s`, `0.5 m` regular wave over constant `5 m` depth and asserts positive shoreward propagation without amplitude growth above `2%` before the sponge layer.

- [x] **Step 2: Verify PlayMode tests fail**

Run: `./scripts/unity_test.sh playmode`

Expected: compile failure for missing GPU solver types.

- [x] **Step 3: Implement conservative base kernels**

Store `depth, momentumX, momentumZ, surfaceElevation` in `R32G32B32A32_SFloat` ping-pong textures and bathymetry in `R32_SFloat`. Use a finite-volume update of:

```text
U = [h, hu, hv]
F(U) = [hu, hu^2 + 0.5*g*h^2, huv]
G(U) = [hv, huv, hv^2 + 0.5*g*h^2]
```

Compute HLL fluxes in X and Z, include a well-balanced bed-slope source, clamp cells below `0.01 m` to dry with zero momentum, apply boundary forcing offshore, reflective side boundaries, and a 16-cell cosine sponge at the shoreward edge. Dispatch separate `FluxX`, `FluxZ`, `Update`, `Boundary`, and `FaultReduce` kernels to avoid cross-thread write hazards.

- [x] **Step 4: Add the weakly dispersive pre-break correction**

Implement the Peregrine-style correction

```text
u_t - (d^2/3) grad(div(u_t)) = -g grad(eta) - (u dot grad)u
```

with six Jacobi iterations over the acceleration field. *(Superseded 2026-09-02: on the production grid α/dx² is 40–170 and six Jacobi sweeps leave the swell non-dispersive, so the operator is now factorised into exact line solves along z then x plus one defect correction — see `WaveSolver.compute` `DispersionForwardZ`…`DispersionResidual`.)* Multiply the dispersive term by `1 - breakerMask` so active breakers use only the shock-capturing base update. Unit-test the correction by comparing measured phase speed at periods `4 s`, `8 s`, and `12 s` against `omega^2 = g k tanh(k d)` with less than `5%` error.

- [x] **Step 5: Add CFL substeps and fault preservation**

Before each public tick, reduce maximum `abs(u) + sqrt(g*h)` and select `ceil(maxSpeed * publicDt / (0.45 * minCellSize))` substeps, clamped to `1...16`. If more than 16 are required, or any kernel reports negative/non-finite depth or momentum, stop dispatching, set `SolverFault`, and keep the previous published snapshot.

- [x] **Step 6: Run solver tests**

Run: `./scripts/unity_test.sh playmode`

Expected: still-water, constant-depth propagation, dispersion, wet/dry, sponge, fault, and deterministic-reset tests pass on Metal.

- [x] **Step 7: Commit the nearshore solver**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Solver Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/NearshoreSolverTests.cs
git commit -m "feat: add Metal nearshore wave solver"
```

### Task 6: Track Breaking, Whitewater, and Energy Decay

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Breaking/BreakerPhase.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Breaking/BreakerInputs.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Breaking/BreakerCellState.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Breaking/BreakerParameters.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Breaking/BreakerClassifier.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Breaking/BreakerSystem.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Breaking/Breaker.compute`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/EditMode/BreakerClassifierTests.cs`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/BreakerIntegrationTests.cs`

**Interfaces:**
- Consumes: current depth, elevation, velocity, gradient, and previous breaker phase.
- Produces: persistent `BreakerPhase`, breaker direction, roller energy, dissipation, and `breakerMask` for the solver's dispersive switch.

- [x] **Step 1: Write failing lifecycle tests**

```csharp
[Test]
public void BreakerUsesHysteresisInsteadOfOneTickFlicker()
{
    var classifier = new BreakerClassifier();
    var state = BreakerCellState.None;
    state = classifier.Advance(state, new BreakerInputs(0.82f, 0.42f, 1.05f), 1f / 60f);
    Assert.That(state.Phase, Is.EqualTo(BreakerPhase.Onset));
    state = classifier.Advance(state, new BreakerInputs(0.70f, 0.20f, 0.85f), 1f / 60f);
    Assert.That(state.Phase, Is.Not.EqualTo(BreakerPhase.None));
}
```

Inputs are wave-height/depth ratio, front-face slope, and local Froude number. Onset requires ratio `>=0.70`, slope `>=0.35`, and Froude `>=0.40` for two ticks (depth-averaged: the crest Froude of a long wave is about eta/h, so a kinematic ~1 threshold never trips; 0.95 let a 2.5 m swell cross the 1.5 m reef shelf unbroken). Exit requires ratio `<0.55` and roller energy `<0.02` for twelve ticks.

- [x] **Step 2: Verify lifecycle tests fail**

Run: `./scripts/unity_test.sh editmode`

Expected: compile failure for missing breaker types.

- [x] **Step 3: Implement CPU reference and GPU lifecycle**

Implement states `None -> Onset -> Active -> Collapsing -> Bore -> Dissipated -> None`. Carry phase age and roller energy per cell. During Active and Collapsing, transfer the removed dispersive energy into roller energy. During Bore, advect roller energy with the flow and decay it exponentially with a `1.5 s` half-life. Use the same constants in `BreakerClassifier.cs` and `Breaker.compute` through a packed `BreakerParameters` constant buffer.

- [x] **Step 4: Add break-front continuity**

Apply one eight-neighbor dilation to Onset cells and require connection to an existing front or three adjacent onset candidates. The PlayMode test injects a shoaling wave over a plane beach and asserts one continuous front, ordered phase progression, shoreward roller transport, and monotonically decreasing total wave-plus-roller energy after breaking.

- [x] **Step 5: Run breaker tests**

Run: `./scripts/unity_test.sh editmode && ./scripts/unity_test.sh playmode`

Expected: lifecycle, hysteresis, front continuity, energy transfer, and dissipation tests pass.

- [x] **Step 6: Commit breaker physics**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Breaking Game/Assets/GnarShredder/WaveLab/Tests
git commit -m "feat: add persistent breaking wave lifecycle"
```

### Task 7: Add Localized Overturning Crest Sheets

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Crest/CrestSheetSystem.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Crest/CrestSheet.compute`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Crest/CrestSheet.shader`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/CrestSheetTests.cs`

**Interfaces:**
- Consumes: Active/Collapsing breaker-front cells, surface position, normal, velocity, roller energy.
- Produces: bounded crest vertices carrying position, velocity, volume, age, active flag, and impact transfer back to the roller field.

- [x] **Step 1: Write the failing crest-capacity test**

```csharp
[UnityTest]
public IEnumerator CrestBuffersStayBoundedAndReturnMomentumOnImpact()
{
    using var fixture = CrestFixture.CreateSingleBreakingFront(96);
    fixture.Step(240);
    yield return fixture.Readback();
    Assert.That(fixture.ActiveVertexCount, Is.LessThanOrEqualTo(CrestSheetSystem.MaxVertices));
    Assert.That(fixture.AbsorbedVolume, Is.GreaterThan(0f));
    Assert.That(fixture.OrphanedVertexCount, Is.EqualTo(0));
}
```

- [x] **Step 2: Verify the test fails**

Run: `./scripts/unity_test.sh playmode`

Expected: compile failure for missing crest-sheet types.

- [x] **Step 3: Implement crest emission and advection**

Allocate a fixed `131072`-vertex structured buffer plus append/consume free lists. Emit one strip segment per active breaker-front cell when front slope exceeds `0.45`. Initial velocity is local surface velocity plus `0.6 * sqrt(g*depth)` along the breaker direction and `0.25 * sqrt(g*depth)` upward. Advect with gravity and sampled water velocity drag.

- [x] **Step 4: Implement collision and absorption**

When a vertex crosses the base surface, accumulate its volume and horizontal momentum into an impact texture, deactivate it, and return its index to the free list. `BreakerSystem` consumes that impact texture on the next tick and adds the values to bore depth, momentum, and roller energy. Vertices older than `2.5 s` are absorbed at their projected surface position.

- [x] **Step 5: Render procedurally without CPU mesh rebuilds**

Use `Graphics.DrawProceduralIndirect` with the active count buffer. The shader draws connected ribbon triangles, shades them with the same water colors, and uses roller energy for opacity and foam. Renderer code does not modify crest physics buffers.

- [x] **Step 6: Run crest tests and commit**

Run: `./scripts/unity_test.sh playmode`

Expected: capacity, impact transfer, lifetime, reset, and zero-orphan tests pass.

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Crest Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/CrestSheetTests.cs
git commit -m "feat: add overturning crest sheets"
```

### Task 8: Publish Physics Queries and Render the Surface

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Query/WaterQueryService.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Rendering/WaterSurfaceRenderer.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Rendering/WaterSurface.shader`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/WaterQueryTests.cs`

**Interfaces:**
- Consumes: immutable `WaveFieldSnapshot`.
- Produces: `WaterQueryService.RequestSamples(IReadOnlyList<Vector2>, Action<IReadOnlyList<WaveSample>>)` and a renderer that samples the same completed solver textures.

- [x] **Step 1: Write the failing query isolation test**

```csharp
[UnityTest]
public IEnumerator QueryReturnsSolverNormalAndBreakingState()
{
    using var fixture = WaterQueryFixture.CreateKnownSlope();
    IReadOnlyList<WaveSample> result = null;
    fixture.Query.RequestSamples(new[] { Vector2.zero }, samples => result = samples);
    yield return new WaitUntil(() => result != null);
    Assert.That(result[0].SurfaceNormal, Is.EqualTo(fixture.ExpectedNormal).Using(Vector3ComparerWithEqualsOperator.Instance));
    Assert.That(result[0].BreakerPhase, Is.EqualTo(BreakerPhase.Active));
}
```

- [x] **Step 2: Verify the query test fails**

Run: `./scripts/unity_test.sh playmode`

Expected: compile failure for missing query and renderer types.

- [x] **Step 3: Implement physics-only sampling**

Dispatch a small query compute kernel against solver state textures and return results with `AsyncGPUReadback`. Each `WaveSample` contains height, surface normal, horizontal and vertical velocity, acceleration, depth, bathymetry normal, breaker phase/direction, roller energy, and crest occupancy/velocity. Reject positions outside the domain with `IsValid=false`; never clamp them to a misleading shoreline sample.

- [x] **Step 4: Implement tiled GPU displacement rendering**

Create one static `256 x 256` grid mesh split into camera-centered tiles. The vertex shader converts each vertex to simulation UV, samples surface height, and displaces vertically. Normals come from neighboring solver samples. Foam color comes from roller energy and crest impact; it does not alter geometry or query output.

- [x] **Step 5: Run query/render smoke tests and commit**

Run: `./scripts/unity_test.sh playmode`

Expected: query accuracy, out-of-domain failure, immutable snapshot, and renderer-without-readback tests pass.

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Query Game/Assets/GnarShredder/WaveLab/Runtime/Rendering Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/WaterQueryTests.cs
git commit -m "feat: expose and render wave simulation state"
```

### Task 9: Build the Wave Lab Scene, Controls, and Diagnostics

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabController.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabCamera.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabHUD.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabHUD.uxml`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabHUD.uss`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Diagnostics/WaveMetrics.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Diagnostics/WaveDiagnostics.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Editor/WaveLabSceneBuilder.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Scenes/WaveLab.unity`
- Test: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/WaveLabSmokeTests.cs`

**Interfaces:**
- Consumes: all runtime systems from Tasks 2-8.
- Produces: the playable Wave Lab scene with preset, swell, tide, timing, camera, overlay, reset, and replay controls.

- [x] **Step 1: Write the failing scene smoke test**

```csharp
[UnityTest]
public IEnumerator WaveLabSceneExposesEveryApprovedControl()
{
    yield return SceneManager.LoadSceneAsync("WaveLab");
    var root = Object.FindFirstObjectByType<WaveLabController>();
    Assert.That(root, Is.Not.Null);
    Assert.That(root.Hud.ControlNames, Is.EquivalentTo(new[] {
        "Preset", "Swell Height", "Swell Period", "Direction", "Tide",
        "Group Interval", "Pause", "Step", "Speed", "Reset", "Replay"
    }));
}
```

- [x] **Step 2: Verify the smoke test fails**

Run: `./scripts/unity_test.sh playmode`

Expected: scene load or missing-type failure.

- [x] **Step 3: Implement scene composition and controls**

`WaveLabSceneBuilder.Build()` creates the camera, directional light, water renderer, solver controller, diagnostics, and UI document, then saves `WaveLab.unity`. Every parameter change validates settings and performs a deterministic reset. Pause stops public ticks; Step advances exactly one; speed changes real-time accumulation but not the public tick duration.

- [x] **Step 4: Add camera and diagnostics views**

Implement Overview, Shoreline, Side, Overhead, and Follow Crest views. Diagnostic toggles display bathymetry contours, surface grid, velocity vectors, breaker fronts, crest vertices, roller heatmap, volume error, public tick, substep count, frame time, memory, and current `SolverFault`.

- [x] **Step 5: Make UI touch-safe**

Use minimum `48 pt` controls, a collapsible right-side panel on Mac, and a bottom sheet occupying at most `40%` of portrait iPhone height. The water view remains visible while adjusting parameters. Pointer capture belongs to sliders only while dragged.

- [x] **Step 6: Run scene tests and commit**

Run: `./scripts/unity_test.sh playmode`

Expected: scene, control inventory, pause/step, deterministic reset, camera, and fault-panel tests pass.

```bash
git add Game/Assets/GnarShredder/WaveLab
git commit -m "feat: assemble interactive Wave Lab"
```

### Task 10: Add Numerical Regression Runs and Build Pipelines

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Diagnostics/WaveRegressionRunner.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Diagnostics/RegressionScenario.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/WaveRegressionTests.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/Fixtures/plane-beach-reference.json`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/Fixtures/submerged-shelf-reference.json`
- Create: `Game/Assets/GnarShredder/WaveLab/Editor/WaveLabBuild.cs`
- Create: `scripts/build_mac.sh`
- Create: `scripts/build_ios.sh`
- Modify: `README.md`

**Interfaces:**
- Consumes: the completed Wave Lab scene and metric stream.
- Produces: deterministic XML/JSON regression results, a launchable macOS application, and an iOS Xcode project built with Xcode 26.6.

- [x] **Step 1: Write the failing regression inventory test**

```csharp
[Test]
public void RegressionCatalogContainsAllRequiredScenarios()
{
    Assert.That(WaveRegressionRunner.ScenarioNames, Is.EquivalentTo(new[] {
        "StillWaterFlat", "StillWaterSlope", "RegularWaveConstantDepth",
        "PlaneBeachBreaking", "SubmergedShelfBreaking", "ObliquePointRefraction",
        "PointMirror", "RepeatedGroups", "ParameterExtremes", "ForcedFault"
    }));
}
```

- [x] **Step 2: Verify the inventory test fails**

Run: `./scripts/unity_test.sh editmode`

Expected: compile failure for missing `WaveRegressionRunner`.

- [x] **Step 3: Commit the two external reference cases**

Create fixture JSON with SI-unit bathymetry coordinates, still-water depth, incident height/period, measured gauge positions, measured surface-height series or published summary values, source DOI, source figure/table identifier, and digitization uncertainty. Transcribe the regular plane-slope and submerged-bar experimental cases reported by Madsen, Sørensen, and Schäffer (1997), DOI `10.1016/S0378-3839(97)00028-8`; do not derive expected values from this game's solver. A second person or a separate pass must compare every transcribed axis value and unit against the paper before the fixtures are accepted. `RegressionScenario.Load(TextAsset)` rejects a fixture unless every numeric value is finite, bathymetry coordinates are monotonically ordered, each gauge contains samples, the source locator names the exact figure or table, and digitization uncertainty is positive.

The fixed JSON fields are `name`, `source.doiOrUrl`, `source.locator`, `source.digitizationUncertainty`, `stillWaterDepth`, `incidentWaveHeight`, `incidentWavePeriod`, `bathymetryXZ`, and `gauges`. The fixture-loader test includes malformed cases for zero period, empty bathymetry, empty gauges, descending coordinates, non-finite samples, and missing source locator.

- [x] **Step 4: Implement metric gates and failure artifacts**

Each scenario writes seed, settings, grid, tick count, volume ledger, maximum/mean surface height, break onset coordinates, peel speed, wave-height decay, substep maximum, faults, frame timings, and memory samples. Fail runs with non-finite values, unhandled negative depth, one-tick breaker flicker, orphaned crest vertices, more than `0.5%` volume error, more than `5%` point-mirror difference, or more than `10%` error against committed plane-beach/shelf fixtures.

On failure, write `TestResults/WaveFailures/<scenario>-<seed>-<tick>.json` containing the full metric record and `TestResults/WaveFailures/<scenario>-<seed>-<tick>.png` containing the diagnostic camera capture. The JSON records the first failing cell, solver fault code, public tick, internal substep, settings, grid, and preset.

- [x] **Step 5: Add deterministic editor build entry points**

`WaveLabBuild.BuildMac()` builds `Builds/macOS/GnarShredder Wave Lab.app` for Apple silicon. `WaveLabBuild.BuildIOS()` builds `Builds/iOS` with bundle identifier `com.ianrichardson.gnarshredder`, IL2CPP, ARM64, Metal, and automatic signing left to the checked-in Xcode project settings.

The wrappers call the pinned editor:

```bash
#!/bin/zsh
set -euo pipefail
unity_bin=/Applications/Unity/Hub/Editor/6000.3.22f1/Unity.app/Contents/MacOS/Unity
"$unity_bin" -batchmode -quit -projectPath "$PWD/Game" \
  -executeMethod GnarShredder.WaveLab.Editor.WaveLabBuild.BuildMac \
  -logFile "$PWD/TestResults/build-mac.log"
```

The iOS wrapper changes only the executed method to `BuildIOS` and log filename.

- [x] **Step 6: Run the complete automated gate**

Run:

```bash
./scripts/unity_test.sh editmode
./scripts/unity_test.sh playmode
./scripts/build_mac.sh
./scripts/build_ios.sh
DEVELOPER_DIR=/Applications/Xcode-26.6.0.app/Contents/Developer \
  xcodebuild -project Builds/iOS/Unity-iPhone.xcodeproj \
  -scheme Unity-iPhone -configuration Release \
  -destination 'generic/platform=iOS' CODE_SIGNING_ALLOWED=NO build
```

Expected: zero Unity test failures, a launchable Mac app, and a successful unsigned iOS Release compile.

- [ ] **Step 7: Run physical and visual validation**

Install and launch the iOS build on the available recent iPhone or iPad. Run a ten-minute Repeated Groups soak with diagnostics capture. Accept only if at least `95%` of frames meet `16.7 ms`, the public clock loses no accumulated time, memory plateaus, thermal state does not become critical, and no solver fault occurs. Capture slow-motion Beach Break and Right Point runs showing shoaling, progressive onset, peel, forward lip motion, whitewater transport, dissipation, and reformation.

- [x] **Step 8: Commit verified build and regression tooling**

```bash
git add Game/Assets/GnarShredder/WaveLab scripts README.md
git commit -m "test: add Wave Lab regression and Apple builds"
git status --short --branch -uall
```

Expected: clean `main`. If a remote is configured by this point, pull with rebase, rerun the automated gate after conflict resolution, and push `main`.
