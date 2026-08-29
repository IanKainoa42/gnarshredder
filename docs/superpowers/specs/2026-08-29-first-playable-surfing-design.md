# First Playable Surfing Design

**Date:** 2026-08-29  
**Status:** Proposed  
**Targets:** macOS and iOS/iPadOS through the existing Unity project

## Goal

Turn the existing Beach Break Wave Lab into one playable surfing loop: paddle into an incoming wave, hold Pop to Feet, release it to stand, trace a line to request a turn, ride, then paddle again. The board must be moved by sampled water physics, never by water rendering or direct player positioning.

## Scope

This milestone adds a physical surfboard surrogate only. It has a simple board mesh and no animated human, scoring, tricks, wipeout animation, multiplayer, or point-break tuning. Beach Break is the only supported preset for the playable loop; existing diagnostic views and other presets remain available.

## Architecture

`SurfboardController` owns the board `Rigidbody`, its locomotion state, and player input. It has no water-simulation code. Each fixed update it asks `BoardWaterSampler` for the latest `WaterQueryService` samples at five board-local hull points: nose, tail, left rail, right rail, and fin cluster. The sampler translates those samples into buoyancy, hydrodynamic drag, water-current carry, and a wave-face drive force.

GPU water readback is asynchronous, so the sampler retains the latest complete sample set and marks its age. A missing or stale sample produces only gravity and normal rigidbody behavior; it never invents water height. The controller caps the board to a stable surface-following response and does not write directly to the board transform.

```text
Touch / mouse input -> SurfInputState -> SurfboardController -> Rigidbody forces
                                           ^                     |
                                           |                     v
WaterQueryService -> BoardWaterSampler -> latest wave samples <- board hull points
```

## Controls and State

The control state is `Paddling`, `Popping`, `Standing`, and `Recovering`.

- Holding **Paddle** applies forward paddle thrust while prone.
- Holding **Sprint** multiplies paddle thrust only while Paddle is held.
- Holding **Pop to Feet** enters `Popping`: the board retains a higher rail-grip stabilizing torque.
- Releasing **Pop to Feet** transitions to `Standing` and removes that extra rail grip.
- A touch or mouse drag traces a short desired direction in screen space. While standing, it becomes a normalized steer request. The controller converts it into bounded lean and yaw torque; it never changes position, velocity, or rotation directly.

The first HUD exposes large hold buttons for Paddle, Sprint, and Pop to Feet. Touches outside these buttons feed the trace input. On Mac, the same controls are keyboard-accessible and mouse drag traces the line.

## Board–Water Forces

For each valid hull sample, submerged depth is the sampled surface height minus that hull point’s world height. Positive submersion creates an upward spring force with vertical damping. The board also receives water-current carry proportional to its velocity difference from sampled horizontal water velocity.

Standing on a sloped wave face adds a bounded downhill/tangential drive term. Fin grip reduces sideways drift relative to the board’s forward direction and converts a steer request into a limited yaw/roll response. Paddle thrust acts only in `Paddling`; the sprint multiplier is ignored unless Paddle is also held. Forces and torques are scaled by fixed timestep and applied through `Rigidbody.AddForceAtPosition` / `AddTorque`.

All tunable constants live in `SurfboardTuning`: board mass, buoyancy, damping, current carry, paddle thrust, sprint multiplier, fin grip, maximum steering torque, and maximum sample age. It is a validated serializable value object so ranges can be unit-tested without a scene.

## Scene and Camera

`WaveLabSceneBuilder` creates a board above the Beach Break takeoff zone and attaches the input, board, water-sampler, and presentation components. The follow camera tracks the board after it enters `Standing`; non-follow diagnostic camera views continue to work. Board placement resets when the simulation resets or the board leaves the wet domain.

## Safety and Failure Handling

- Invalid, out-of-domain, or stale water samples are ignored rather than extrapolated.
- Board forces are clamped to finite ranges; non-finite inputs trigger a safe reset to the takeoff zone.
- A water-query callback is never issued while another request is outstanding.
- Reset disposes board-side pending state and reacquires samples from the new solver snapshot.

## Tests

EditMode tests cover `SurfboardTuning` validation and pure `SurfControlState` transitions: sprint cannot amplify absent paddle input, Pop release enters standing, and trace values are normalized and bounded.

PlayMode tests create a board with deterministic synthetic water samples and verify buoyancy lifts a submerged board, paddle only drives the prone state, and standing trace input changes torque without teleporting the rigidbody. Existing Wave Lab tests remain unchanged and must continue to pass.

## Acceptance

- On iPad and Mac, the player can paddle, sprint-paddle, Pop to Feet, release to stand, trace a direction, and visibly turn down the Beach Break face.
- The board remains driven by live sampled water state, including wave current and slope; no render texture is read for gameplay.
- Input uses only the three hold buttons plus trace steering.
- A reset reliably returns the board to the takeoff zone with no stale callbacks applying forces.
- EditMode, PlayMode, iOS build, physical-device installation, launch, and visual playthrough succeed.
