# Teahupoʻo exploration preset

Select **Wave → Teahupoʻo · Tahiti**. Selection loads 3.5 m swell, 16 s period,
normal incidence, +0.4 m tide offset, and 48 s group spacing. Subsequent slider
changes and Reset keep your edits. Tapping Teahupoʻo again restores all five
starting conditions, even when it is already selected. The Mac diagnostic launch environment also
accepts `WAVELAB_PRESET=Teahupoo` and `WAVELAB_VIEW=Overview|Side|Overhead`.

This is an **inspired, idealized nearshore crop**, not surveyed bathymetry or a
reconstruction of a recorded day. It adds no geographic scenery. Existing
solver and overturning-lip approximations remain in use.

## Physical inputs

The default 120 × 150 m domain has an 18 m offshore boundary, a steep reef
transition to a 2.8 m shelf, and a 9 m pass along the negative-X flank. Reef scaling
is enabled with swell height (up to 2x ceiling), deepening both offshore and shelf
depths so large swells shoal into genuine 5–7 m+ faces. The ledge
reaches the positive-X peak first, then retreats shoreward toward negative X (0.42
peel shift), producing the geometry for a left break. Shoreward closure shoals
both the shelf and pass gradually to dry beach to prevent reflective backwash,
and side absorbers start at the reef approach row.
The numeric dimensions are design inputs; they were not digitized from a survey.
As with the other analytic presets, horizontal distances scale with the domain.

Unlike the generic Reef preset, increasing swell does not deepen or move this
reef. Tide changes water depth over the fixed profile. The forcing calculation
uses the same offshore depth and tide as the solver, including negative tide.

The qualitative basis is the abrupt deep-water-to-reef transition and adjacent
pass described by [NASA Earth Observatory](https://science.nasa.gov/earth/earth-observatory/tahitis-heavy-waves-150079/)
and [Météo-France Polynésie](https://meteo.pf/fr/actualites/teahupoo-quand-la-vague-mythique-se-reveille).
Neither source validates the preset's numeric geometry or generated barrel.

## Verification and limits

CPU tests check the fixed shelf, deep channel, left-oriented shoaling contours,
uniform offshore forcing boundary, positive depths, and left rider orientation.
GPU tests check selection/reset behavior, tide reaching the sampled water depth,
72 seconds of reference conditions without solver faults, active breaking, and
an emitted lip mesh. The GPU test writes `TestResults/teahupoo.png` for review.

These checks establish integration and simulated breaking, not real-world
accuracy. Survey import, matched footage with known swell/tide, measured peel
speed and barrel cross-section comparisons, and device performance remain
separate validation work. Mavericks and Nazaré are documented in [mavericks-nazare.md](mavericks-nazare.md).

### Local run, 2026-09-16 (Mac / Metal)

- EditMode: 480 passed, 1 skipped, 0 failed.
- Existing scene/reef PlayMode regression: 5 passed, 0 failed.
- Teahupoʻo PlayMode: both tests passed; 4,320 ticks (72 simulated seconds),
  peak sampled elevation 3.518 m, 2,107 active-breaker sample observations,
  maximum 8,220 lip vertices. Elevation is not crest-to-trough face height;
  sample observations are not independent wave counts.
- The generated overview capture was inspected: an angled breaking front and
  lip are visible. This was not a footage-matched barrel validation.
- Standalone macOS build succeeded and was launched and visually inspected.
  Automated pointer clicks did not open the Unity menu, so a real menu-click
  acceptance check remains unverified; controller selection/reset tests passed.
