# First Playable Surfing Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the Beach Break playable through physical board–water interaction, three hold controls, and trace-to-steer input.

**Architecture:** `SurfControlState` and `SurfboardTuning` are pure, testable contracts. `BoardWaterSampler` adapts asynchronous `WaterQueryService` data into the latest five hull samples; `SurfboardController` applies bounded forces and torque to a Rigidbody. Scene, camera, and HUD connect the board without changing the wave solver.

**Tech Stack:** Unity 6000.3.22f1, C# 9, Unity Physics, Unity Test Framework, IMGUI HUD, Metal compute water simulation.

**Spec:** `docs/superpowers/specs/2026-08-29-first-playable-surfing-design.md`

## Global Constraints

- Gameplay consumes `WaterQueryService` only; no renderer displacement, material, or foam texture becomes physics input.
- Beach Break is the only supported playable preset. No character animation, tricks, scoring, or multiplayer.
- Inputs are hold Paddle, hold Sprint while paddling, hold/release Pop to Feet, and touch/mouse trace steering.
- Normal locomotion uses `Rigidbody.AddForceAtPosition` and `Rigidbody.AddTorque`, never transform steering or water-follow positioning.
- Invalid, stale, or out-of-domain water samples produce no water force.
- Completion requires EditMode, PlayMode, iOS export/build, physical iPad install/launch, and a visual playthrough.

---

### Task 1: Define Rider State and Tuning

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Surfing/SurfControlState.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Surfing/SurfInputState.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Surfing/SurfboardTuning.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/EditMode/SurfControlStateTests.cs`

**Interfaces:**
- Produces: `SurfControlState.Advance(bool paddleHeld, bool popHeld)`, `SurfInputState.Create(bool paddleHeld, bool sprintHeld, bool popHeld, Vector2 trace)`, and `SurfboardTuning.Validated()`.
- Consumed by: `SurfboardController` in Task 3.

- [ ] **Step 1: Write failing controls tests**

```csharp
[Test]
public void ReleasingPopTransitionsFromPoppingToStanding()
{
    var state = SurfControlState.Paddling;
    state = state.Advance(paddleHeld: true, popHeld: true);
    state = state.Advance(paddleHeld: true, popHeld: false);
    Assert.That(state, Is.EqualTo(SurfControlState.Standing));
}

[Test]
public void SprintIsIgnoredWithoutPaddling()
{
    var input = SurfInputState.Create(false, true, false, Vector2.zero);
    Assert.That(input.PaddleMultiplier, Is.EqualTo(0f));
}
```

- [ ] **Step 2: Run RED**

Run: `./scripts/unity_test.sh editmode`

Expected: compilation failure because the new rider contracts are absent.

- [ ] **Step 3: Implement the smallest contracts**

```csharp
public enum SurfControlState { Paddling, Popping, Standing, Recovering }

public static SurfControlState Advance(this SurfControlState state, bool paddleHeld, bool popHeld)
{
    if (popHeld) return SurfControlState.Popping;
    if (state == SurfControlState.Popping) return SurfControlState.Standing;
    return paddleHeld ? SurfControlState.Paddling : state;
}
```

Clamp trace magnitude to 1, make paddle multiplier zero without Paddle, and clamp all tuning values to finite positive ranges.

- [ ] **Step 4: Run GREEN**

Run: `./scripts/unity_test.sh editmode`

Expected: all EditMode tests pass.

- [ ] **Step 5: Commit**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Surfing Game/Assets/GnarShredder/WaveLab/Tests/EditMode/SurfControlStateTests.cs
git commit -m "feat: add surf control and tuning contracts"
```

### Task 2: Sample Water at Hull Points

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Surfing/BoardWaterSamples.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Surfing/BoardWaterSampler.cs`
- Modify: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabController.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/BoardWaterSamplerTests.cs`

**Interfaces:**
- Produces: `BoardWaterSamples Latest`, `bool IsFresh(float now, float maximumAge)`, and `RequestIfReady(WaterQueryService query, Transform board, float now)`.
- Consumed by: `SurfboardController`.

- [ ] **Step 1: Write a failing sampler test**

```csharp
[UnityTest]
public IEnumerator SamplerRetainsFiveFreshHullSamples()
{
    var sampler = new BoardWaterSampler();
    sampler.SetSyntheticSamples(ValidSamples(5), sampledAt: 1f);
    Assert.That(sampler.Latest.Count, Is.EqualTo(5));
    Assert.That(sampler.Latest.IsFresh(1.05f, 0.2f), Is.True);
    yield return null;
}
```

- [ ] **Step 2: Run RED**

Run: `./scripts/unity_test.sh playmode`

Expected: compilation failure because sampler types are absent.

- [ ] **Step 3: Implement one-request sampling**

Define exactly five board-local offsets: nose `(0, 0.06, 0.75)`, tail `(0, 0.06, -0.75)`, rails `(-0.28, 0.04, 0)` and `(0.28, 0.04, 0)`, and fin cluster `(0, -0.08, -0.35)`. Project them to X/Z query positions. Keep one callback outstanding; atomically replace samples only after a complete five-sample valid result. Add:

```csharp
public WaterQueryService CreateWaterQueryService()
{
    return IsReady ? new WaterQueryService(Grid, _solver.Snapshot) : null;
}
```

to `WaveLabController`.

- [ ] **Step 4: Run GREEN**

Run: `./scripts/unity_test.sh playmode`

Expected: all PlayMode tests pass.

- [ ] **Step 5: Commit**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Surfing Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabController.cs Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/BoardWaterSamplerTests.cs
git commit -m "feat: sample wave state at board hull points"
```

### Task 3: Apply Force-Driven Board Control

**Files:**
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Surfing/SurfboardController.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Runtime/Surfing/SurfTraceInput.cs`
- Create: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/SurfboardControllerTests.cs`

**Interfaces:**
- Consumes: Task 1 controls/tuning, Task 2 water samples, Rigidbody, and `CreateWaterQueryService()`.
- Produces: `SurfControlState State`, `SetInput(SurfInputState input)`, and `ResetTo(Vector3 position)`.

- [ ] **Step 1: Write failing physics tests**

```csharp
[UnityTest]
public IEnumerator SubmergedBoardReceivesUpwardBuoyancy()
{
    var board = CreateBoardWithSyntheticWater(surfaceHeight: 1f, boardHeight: 0f);
    yield return new WaitForFixedUpdate();
    Assert.That(board.Body.velocity.y, Is.GreaterThan(0f));
}

[UnityTest]
public IEnumerator StandingTraceAppliesTurnWithoutTeleport()
{
    var board = CreateBoardWithSyntheticWater(1f, 0f);
    board.SetInput(SurfInputState.Create(true, false, true, Vector2.zero));
    board.SetInput(SurfInputState.Create(true, false, false, Vector2.right));
    var start = board.transform.position;
    yield return new WaitForFixedUpdate();
    Assert.That(board.Body.angularVelocity.y, Is.Not.EqualTo(0f));
    Assert.That(board.transform.position, Is.EqualTo(start));
}
```

- [ ] **Step 2: Run RED**

Run: `./scripts/unity_test.sh playmode`

Expected: compilation failure because `SurfboardController` is absent.

- [ ] **Step 3: Implement bounded water physics and tracing**

In `FixedUpdate`, request samples only when one is not pending. At valid submerged hull points apply vertical spring force `submersion * buoyancy - pointVelocity.y * damping`; apply current carry from sampled horizontal water velocity. In Standing add tangential face drive from surface normal and fin side-slip correction at the fin point. Paddle applies only in Paddling; sprint is already encoded by `PaddleMultiplier`. Standing trace drives clamped yaw/roll torque. Ignore stale samples, clamp every force/torque, and never assign transform, velocity, or rotation for normal locomotion.

`SurfTraceInput` turns a non-HUD pointer drag into a normalized screen delta and calls `SetInput`.

- [ ] **Step 4: Run GREEN**

Run: `./scripts/unity_test.sh playmode`

Expected: all PlayMode tests pass.

- [ ] **Step 5: Commit**

```bash
git add Game/Assets/GnarShredder/WaveLab/Runtime/Surfing Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/SurfboardControllerTests.cs
git commit -m "feat: add force-driven surfboard controller"
```

### Task 4: Integrate Board, Controls, Reset, and Camera

**Files:**
- Modify: `Game/Assets/GnarShredder/WaveLab/Editor/WaveLabSceneBuilder.cs`
- Modify: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabController.cs`
- Modify: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabHUD.cs`
- Modify: `Game/Assets/GnarShredder/WaveLab/Runtime/UI/WaveLabCamera.cs`
- Modify: `Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/WaveLabSmokeTests.cs`

**Interfaces:**
- Consumes: Task 3 board component.
- Produces: scene-created physical board, control names `Paddle`, `Sprint`, and `Pop to Feet`, reset-to-takeoff, standing follow camera.

- [ ] **Step 1: Write failing scene integration test**

```csharp
[UnityTest]
public IEnumerator BeachBreakSceneProvidesPlayableBoardControls()
{
    yield return SceneManager.LoadSceneAsync("WaveLab");
    var root = Object.FindFirstObjectByType<WaveLabController>();
    Assert.That(Object.FindFirstObjectByType<SurfboardController>(), Is.Not.Null);
    Assert.That(root.Hud.ControlNames, Does.Contain("Paddle"));
    Assert.That(root.Hud.ControlNames, Does.Contain("Sprint"));
    Assert.That(root.Hud.ControlNames, Does.Contain("Pop to Feet"));
}
```

- [ ] **Step 2: Run RED**

Run: `./scripts/unity_test.sh playmode`

Expected: scene test fails because rider components and hold controls are absent.

- [ ] **Step 3: Wire player-facing objects**

Create a board primitive (1.8 m × 0.45 m × 0.12 m), Rigidbody with interpolation and continuous collision, and `SurfboardController` at takeoff `(0, 1.4, -12)`. Store it in `WaveLabController`, reset it with every simulation reset, and select Beach Break when playable mode starts. Add three 96 px hold buttons below the diagnostics panel; reserve their screen rectangles from trace input. Follow the board from 6 m above/back only while standing; preserve named diagnostic camera views.

- [ ] **Step 4: Run GREEN**

Run: `./scripts/unity_test.sh playmode`

Expected: all PlayMode tests pass and the loaded scene includes the rider controls.

- [ ] **Step 5: Commit**

```bash
git add Game/Assets/GnarShredder/WaveLab/Editor/WaveLabSceneBuilder.cs Game/Assets/GnarShredder/WaveLab/Runtime/UI Game/Assets/GnarShredder/WaveLab/Tests/PlayMode/WaveLabSmokeTests.cs
git commit -m "feat: add playable surf controls to wave lab"
```

### Task 5: Verify iPad Play Loop

**Files:**
- Modify: `docs/superpowers/specs/2026-08-29-first-playable-surfing-design.md` only for an implementation-driven correction.

**Interfaces:**
- Consumes: completed rider system, `scripts/unity_test.sh`, `scripts/build_ios.sh`.
- Produces: a signed, installed build with visual proof of board movement and steering.

- [ ] **Step 1: Run the full suite**

Run: `./scripts/unity_test.sh editmode && ./scripts/unity_test.sh playmode`

Expected: zero failures.

- [ ] **Step 2: Export iOS and build signed product**

Run: `./scripts/build_ios.sh`, then build with Xcode 27 beta and team `WC46K49VFA` into `/Users/ianrichardson/Library/Developer/Xcode/DerivedData/GnarShredderWaveLab-iPad`.

Expected: Unity and Xcode both exit 0.

- [ ] **Step 3: Install, launch, and capture ianPad**

Install and launch bundle `com.ianrichardson.gnarshredder` using `xcrun devicectl`; capture a screenshot only after Paddle, Pop-release standing, and trace steering have been exercised.

Expected: a board floats on sampled water, responds to the three hold controls and trace, and neither teleports nor receives stale-sample forces.

- [ ] **Step 4: Commit any final verification documentation**

```bash
git add docs/superpowers/specs/2026-08-29-first-playable-surfing-design.md
git commit -m "docs: record playable surf verification"
```

