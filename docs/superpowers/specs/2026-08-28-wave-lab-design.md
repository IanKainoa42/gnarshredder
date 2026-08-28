# GnarShredder Wave Lab Design

**Date:** 2026-08-28

**Status:** Draft approved in chat; awaiting written-spec review

**Targets:** Recent Apple-silicon Macs and recent iPhones/iPads

**Engine:** Unity 6, Universal Render Pipeline, Metal compute

## Purpose

GnarShredder is a solo surfing simulation built around believable wave behavior and surfboard interaction. The first milestone is not a game or a visual demo. It is a standalone Wave Lab that proves the project can generate repeatable beach-break and point-break waves that shoal, refract, peel, collapse, dissipate, and reform in real time on recent Apple hardware.

The Wave Lab establishes the physical water state that later gameplay will consume. Rendering may simplify appearance, but it must never become the source of truth for board forces.

## Product Decisions

- Mac and iOS/iPadOS share one Unity project and simulation implementation.
- The first milestone contains no surfer, board, scoring, competition, multiplayer, or trick system.
- Wave behavior has priority over photorealistic rendering.
- Breaks come from presets rather than a player-authored seabed editor.
- The initial presets are a beach break, a right point break, and a mirrored left point break.
- The eventual game is solo free-surf: paddle, catch a wave, surf, recover, and paddle back out.
- Eventual riding input traces a short desired line ahead of the surfer. The line requests weight shifts; it never moves or rotates the board directly.
- Eventual non-riding controls are hold Paddle, hold Sprint while paddling, and hold/release Pop to Feet. Releasing Pop to Feet releases the rails and completes the transition to standing.
- An automatic third-person camera preserves the mouse or touch surface for line tracing.

## Scope

Wave Lab includes:

- bathymetry-driven break presets;
- a continuous wave-maker boundary;
- a nearshore propagation solver;
- detection and simulation of depth-induced breaking;
- an overturning crest representation;
- whitewater and post-break energy decay;
- a lightweight water renderer driven by simulation state;
- diagnostic overlays, slow motion, pausing, and deterministic replay;
- automated numerical regressions and physical-device performance tests.

Wave Lab explicitly excludes:

- full-domain volumetric Navier-Stokes, SPH, or FLIP simulation;
- weather, wind chop, currents unrelated to wave breaking, and changing seabeds;
- player-created bathymetry;
- characters, boards, gameplay progression, and content production;
- photorealistic caustics, spray, or shoreline scenery.

## Simulation Model

### Domain and state

The pool is a two-horizontal-dimensional grid over a static bathymetry field. Each cell stores water depth, free-surface elevation, depth-averaged horizontal velocity, and solver bookkeeping. The world-facing surface supplies height, normal, velocity, acceleration, breaker state, and breaker energy at any horizontal position.

The simulation uses a fixed public clock. A Courant-Friedrichs-Lewy stability check selects a deterministic number of internal substeps for each public tick. Rendering interpolates between completed states and never changes the solver timestep.

### Wave generation

The offshore boundary injects a repeatable train of directional waves. User controls are:

- break preset;
- swell height;
- swell period;
- swell direction;
- tide level;
- interval between wave groups;
- pause, single step, slow motion, and normal speed.

The wave maker records energy and volume crossing the domain boundary so conservation tests can distinguish expected inflow and outflow from numerical loss.

### Propagation and shoaling

Before breaking, a weakly dispersive Boussinesq-style solver propagates waves across the bathymetry. It must reproduce the behaviors important to surfing:

- wavelength and speed changing with depth;
- refraction around a point or sandbar;
- shoaling and crest steepening;
- left-to-right or right-to-left peeling caused by depth contours;
- set-up and return flow sufficient to influence following waves.

The implementation may use a mathematically equivalent formulation if it satisfies the same regression gates and exposes the same query interface.

### Breaking and whitewater

Breaking is evaluated from local depth, surface gradient, crest kinematics, and flow state. A breaker must remain a tracked event with onset, active, collapsing, bore, and dissipated phases; it must not flicker cell by cell.

When a region breaks, dispersive behavior is smoothly removed locally and a shock-capturing nonlinear shallow-water update treats the broken front as a hydraulic bore. A surface-roller state carries additional momentum, vorticity proxy, and dissipation through the surf zone. This state drives the whitewater mask and will later contribute forces to a surfboard.

The breaking transition must conserve mass, carry momentum forward, dissipate energy rather than deleting wave height, and allow the broken wave to reform when bathymetry permits.

### Overturning crest

A height field cannot represent an overhanging lip. Active breaker fronts therefore produce tracked crest lines with connected particle sheets or an equivalent local three-dimensional surface. The sheet advects from the water velocity, curls forward, collides with the base surface, and transfers its remaining volume, momentum, and breaker energy back into the bore state.

The crest sheet is localized to active breaking regions. It is not a second full-domain fluid solver. Its physical state, rather than its rendered mesh, is exposed to future board interaction.

### Future water-query contract

Wave Lab owns a stable query contract for later gameplay. Given a world position and simulation time, it returns:

- surface height and normal;
- horizontal and vertical water velocity;
- local acceleration;
- depth and bathymetry normal;
- breaking phase and direction;
- roller/whitewater energy;
- crest-sheet occupancy and velocity when present.

The later board solver will sample this contract at hull, rail, and fin points. No gameplay code may read renderer displacement or foam textures as physics input.

## Break Presets

### Beach break

The beach preset contains a sloping beach, an offshore sandbar, and channels around a defined peak. Normal swell creates a peak with left- and right-breaking shoulders. Directional swell shifts the peak and changes the relative quality of each shoulder.

### Point breaks

The right point preset contains an angled headland or reef contour that produces a wave peeling to the rider's right while traveling shoreward. The left point is a mirrored bathymetry that peels to the rider's left and must produce mirrored solver metrics within tolerance. The point must peel rather than collapse along its full length at once.

Tide modifies mean water level over the unchanged bathymetry. Swell settings modify the wave source, not the break geometry.

## Runtime Architecture

Wave Lab is divided into isolated systems with explicit data ownership:

1. `BathymetryPreset` loads immutable depth and boundary data.
2. `WaveMaker` writes the offshore boundary and conservation ledger.
3. `NearshoreSolver` owns the base water fields and fixed-step update.
4. `BreakerSystem` detects, tracks, transitions, and dissipates breakers.
5. `CrestSheetSystem` owns localized overturning geometry and its physical coupling.
6. `WaterQueryService` exposes read-only sampled physics to diagnostics and future gameplay.
7. `WaterRenderer` consumes completed snapshots for mesh displacement, color, foam, and spray.
8. `WaveDiagnostics` records metrics, overlays, deterministic replay inputs, and failure snapshots.

Data flows in that order each simulation tick. Rendering and UI consume immutable completed snapshots, so a delayed frame cannot mutate the water state.

## Wave Lab Interface

The default view is an orbitable overview camera with the active break and incoming wave train visible. The player can switch among shoreline, side/flume, overhead, and follow-crest diagnostic views.

The control panel contains only the approved wave controls and preset picker. Diagnostic controls provide:

- pause, resume, single-step, and simulation speed;
- surface grid and bathymetry contours;
- horizontal velocity vectors;
- breaking threshold and active breaker fronts;
- crest-sheet particles/mesh;
- roller energy and dissipation heatmaps;
- conservation, solver-step, frame-time, and memory readouts;
- reset and replay from the current parameter set and deterministic seed.

Diagnostic overlays are development tools and are excluded from later player-facing builds unless deliberately promoted.

## Numerical Safety and Failure Handling

- Wet/dry boundaries use a defined minimum water depth and never pass negative depth into velocity or square-root calculations.
- Every compute stage checks or reduces non-finite values into a small failure buffer without requiring full GPU readback.
- A violated stability condition increases internal substeps up to a tested ceiling. Exceeding the ceiling pauses the simulation and preserves the last valid snapshot.
- Non-finite state, conservation failure, or an invalid bathymetry pauses the solver, highlights the first failing region, and saves the parameter set, seed, tick, and diagnostic counters.
- Reset restores the last selected preset and parameters without retaining corrupted buffers.
- Quality scaling may reduce spatial resolution or rendering detail between runs. It may not silently change resolution during a deterministic replay.

## Validation

### Automated numerical regressions

The test suite includes:

1. still water over flat and sloped bottoms;
2. regular-wave propagation over constant depth;
3. shoaling and breaking on a plane beach;
4. breaking over a submerged shelf;
5. oblique swell refracting around a point;
6. right/left point-break mirror equivalence;
7. repeated wave groups with whitewater decay and reformation;
8. minimum and maximum approved swell, period, direction, and tide combinations;
9. deterministic replay of a saved parameter set and seed;
10. forced stability and non-finite fault handling.

Acceptance gates are:

- no non-finite values or unhandled negative depths;
- still water remains visually and numerically at rest;
- conservation-ledger error remains below 0.5% of total transported volume during a ten-minute run;
- repeated runs match within floating-point tolerance on the same device class;
- right and left point presets produce mirrored break onset, peel speed, and height decay within 5%;
- calibrated plane-beach and shelf cases reproduce reference break location and post-break wave-height decay within 10%;
- a breaker progresses through its lifecycle without one-tick flicker or orphaned crest sheets.

Reference cases will be derived from published wave-flume measurements used by the selected Boussinesq/breaking formulations, then stored as versioned test fixtures in the repository.

### Visual review

Slow-motion captures must show:

- smooth crest steepening before onset;
- break onset beginning at the shallowest eligible location;
- progressive peeling along point-break contours;
- forward lip motion rather than vertical foam extrusion;
- whitewater carrying momentum down the face;
- plausible energy loss, run-up, and reformation;
- no seams between the base surface, crest sheet, and bore.

Visual approval supplements the numerical gates; it cannot replace them.

### Device performance

The release configuration targets recent Apple-silicon Macs and recent iPhones/iPads. On the selected representative iPhone or iPad:

- presentation targets 60 frames per second;
- at least 95% of frames complete within the 16.7 ms display budget during a ten-minute repeated-wave soak;
- the fixed public simulation clock does not lose accumulated real time;
- memory reaches a stable plateau with no monotonic growth;
- the app does not enter a critical thermal state;
- diagnostics report no solver ceiling, conservation, or non-finite failures.

Mac validation repeats the same scenarios at a higher spatial-quality tier and must preserve behavior within the numerical tolerances above.

## Milestone Exit

Wave Lab is complete only when all three presets pass the numerical and physical-device gates, and human slow-motion review confirms convincing shoaling, peeling, lip formation, collapse, whitewater transport, dissipation, and reformation.

Only then does the project begin the board-and-surfer milestone. That milestone integrates exclusively through `WaterQueryService` and does not rewrite or bypass the validated wave state.

## Technical References

- Madsen, Sørensen, and Schäffer, *Surf Zone Dynamics Simulated by a Boussinesq Type Model. Part I*: <https://doi.org/10.1016/S0378-3839(97)00028-8>
- Borthwick, Judge, Orszaghova, and Taylor, *A 2DH Hybrid Boussinesq-NSWE Solver for Near-Shore Hydrodynamics*: <https://doi.org/10.1016/j.coastaleng.2018.08.014>
- Thürey, Müller-Fischer, Schirm, and Gross, *Real-time Breaking Waves for Shallow Water Simulations*: <https://cgl.ethz.ch/Downloads/Publications/Papers/2007/Thue07b/Thue07b.pdf>
- Unity compute-shader platform support: <https://docs.unity.cn/Manual/class-ComputeShader.html>
