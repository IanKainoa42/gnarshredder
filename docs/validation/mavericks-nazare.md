# Idealized Mavericks and Nazaré

These are **idealized, lab-scale presets, not surveyed recreations**. No survey grid,
real coastline, measured event, or real-world wave-height prediction is included.
The 120 × 150 m pool compresses features into a small nearshore experiment; in
particular, Nazaré does not model its offshore canyon system or record-size waves.

## Geometry and conditions

| Preset | Fixed zero-tide depths | Swell height / period | Local direction | Tide | Group interval | Surfing orientation |
| --- | --- | --- | --- | --- | --- | --- |
| Mavericks | 16 m approach, 3.5 m reef shelf, 7 m right shoulder | 3.2 m / 16 s | +8° | +0.3 m | 48 s | +X right peel; spawn before the ramp |
| Nazaré | 20 m approach/canyon, 3 m shelf, tapered canyon head | 4 m / 18 s | −10° | +0.5 m | 54 s | −X chosen lab shoulder; spawn beside canyon |

Directions are propagation angles relative to local shoreward +Z, **not geographic
compass bearings**. Heights are incident swell heights, not breaking face heights.
These values are authored exploration defaults within the existing solver limits,
not measured conditions or statistical summaries. Nazaré's chosen left shoulder
is a navigation convention for this geometry, not a claim of a single real peel.
The current swell direction rotates the spawn/paddle-out heading, auto-surfer
seaward probe, paddling and riding headings. Recovery transforms into and out of
that local frame, so it still returns toward the original take-off position.

The analytic bed is deterministic and independent of swell height/reef scale.
Tide adds water depth without reshaping the underlying bed. Both presets have a
uniform offshore forcing boundary and an artificial dry shore closure. Selecting
a different named location loads its defaults; resetting or reselecting the current
location preserves edited conditions. Selecting another location and returning
reloads the defaults. The HUD exposes both presets with “Idealized · not surveyed”.
Environment overrides are `WAVELAB_PRESET=Mavericks` and `WAVELAB_PRESET=Nazare`.

## Physical inspiration, not calibration

- [NOAA Mavericks bathymetry explanation](https://sanctuaries.noaa.gov/news/press/2007/pr041607_items.html)
  describes energy convergence over a bedrock reef. This motivates a reef ramp and
  deeper shoulder; the NOAA survey is not imported.
- [Instituto Hidrográfico MONICAN](https://monican.hidrografico.pt/index/en)
  provides the real Nazaré canyon observatory context. This motivates a canyon/shelf
  contrast; no buoy time series, survey or forecast has been used to tune this preset.

## Regression coverage

`LocationPresetTests` checks fixed, finite positive beds, uniform offshore depth,
dry shore closure, reef asymmetry/canyon contrast, default bounds, spawn depth,
heading and auto-surfer peel sign. `LocationPresetSolverTests` checks controller
selection/reset/switching plus GPU propagation for two full group intervals and
travel time for each location on a 64 × 96 grid. It checks solver faults, all four
hydrodynamic channels for finite values, bounded wave elevation, real breaker
activity and deterministic reset replay. Scenario catalog entries are
`MavericksRepeatedGroups` and `NazareRepeatedGroups`.

These are numerical/behavioral regressions, not validation against surveyed
Mavericks or Nazaré. The existing published flume fixtures remain unchanged.
Production-resolution, device-performance and full physical fidelity claims
require separate measurements.

## Measured validation — 2026-09-17

On Unity 6000.3.22f1 / Metal, based on main:

- EditMode: 482 passed, 0 failed, 1 opt-in diagnostic skipped.
- Targeted PlayMode: 22 passed, 0 failed (location tests, scenario catalog,
  existing nearshore solver tests and the end-to-end surfer ride test).
- Mavericks: 6,960 ticks, maximum absolute surface elevation 3.611 m,
  574 active-breaker cell samples across the sampled frames.
- Nazaré: 7,680 ticks, maximum absolute surface elevation 4.372 m,
  498 active-breaker cell samples across the sampled frames.
- Both repeated-group runs remained fault-free and passed reset replay.

Elevations and sampled cell counts above are solver diagnostics on the regression
grid, not real-world wave-face heights or counts of distinct waves.

The same EditMode (482 passed, one opt-in diagnostic skipped) and targeted
PlayMode (22 passed) suites were rerun successfully for TestFlight build 44 on
2026-09-19. The release uses the defaults in the table above.
