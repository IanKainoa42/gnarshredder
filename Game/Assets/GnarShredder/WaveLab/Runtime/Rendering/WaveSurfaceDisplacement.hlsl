#ifndef GNARSHREDDER_WAVE_SURFACE_DISPLACEMENT_INCLUDED
#define GNARSHREDDER_WAVE_SURFACE_DISPLACEMENT_INCLUDED

// The water you see is not the water the solver stores. WaterSurface.shader's
// vertex stage slides every vertex before drawing it - a nudge along the
// breaking direction, a face remap under the barrel, and a slope-proportional
// Gerstner chop - so a crest on screen can sit a metre from the cell that owns
// it. Anything that has to be born *on* that surface (the splash particles) has
// to move the same way, and the only way two stages stay in step is to compute
// it from one source.
//
// Pure math on purpose: every field arrives already sampled. The vertex stage
// reads its neighbours through linear-clamp samplers and the compute kernel
// point-loads them by integer index, and neither of those belongs in here. That
// difference does not go away by sharing the math - a point load against a
// bilinear tap still leaves a sub-cell offset - so this makes the two agree on
// the displacement, not on the sample.
//
// DrawnWaterField.cs mirrors this file and WaterSurface.shader's vertex stage on
// the CPU so the lip mesh roots on the drawn water. Change one, change the other.

/// Crest steepening in breaking cells. Driven by continuous fields only: the
/// mask channel (0/0.5/1) and roller interpolate meaningfully, while the phase
/// enum is per-cell binary and tears the crest silhouette when it gates an
/// offset. The unnormalized direction fades toward zero across front seams
/// instead of snapping. Vertical throw stays small - the lip mesh carries it,
/// and a taller plateau would only bury its root deeper.
float3 WaveLipNudge(float eta, float breakerMask, float2 breakDir, float roller)
{
    float lip = breakerMask * smoothstep(0.0, 0.06, roller);
    float crestMask = saturate(eta * 3.0);
    float amount = lip * crestMask;
    return float3(breakDir.x * amount * 0.45, amount * 0.22, breakDir.y * amount * 0.45);
}

/// Gerstner-style horizontal chop toward crests, with the fold guard that keeps
/// it from shearing the mesh apart.
///
/// remapWeight is how much the face remap has already steepened this column;
/// the remapped face is steep enough on its own that chop on top of it would
/// fold the wall, so chop backs off as the remap comes on. Callers that do not
/// apply the remap pass 0.
///
/// etaGrad comes back fold-damped, because the shading normal has to share the
/// guard: a breaking shock front can land inside one grid cell and spike the
/// raw gradient past any real wave slope, and an undamped gradient flattens
/// normal.y toward zero there - Fresnel reads that as grazing and the surface
/// flashes full sky reflection that pops as the shock crosses cells.
float2 WaveChopOffset(float eta, float etaLeft, float etaRight, float etaBack, float etaFront,
                      float2 cellWorld, float remapWeight, out float2 etaGrad)
{
    etaGrad = float2(
        (etaRight - etaLeft) / max(cellWorld.x * 2.0, 0.001),
        (etaFront - etaBack) / max(cellWorld.y * 2.0, 0.001));

    float chop = 4.0 * (1.0 - remapWeight);

    float d2x = abs(etaRight + etaLeft - 2.0 * eta) / max(cellWorld.x * cellWorld.x, 1e-4);
    float d2z = abs(etaFront + etaBack - 2.0 * eta) / max(cellWorld.y * cellWorld.y, 1e-4);
    float curvature = max(d2x, d2z);
    float foldLimit = 1.2;
    float foldDamping = foldLimit / (foldLimit + chop * curvature);
    chop *= foldDamping;
    etaGrad *= foldDamping;

    // A particle never travels further than the wave is tall: cap the offset at
    // half the local elevation, which varies smoothly along the crest where the
    // slope does not. Without it the face of a breaking wave - ten times steeper
    // than the swell - moved vertices four to twelve metres while the plateau
    // beside them stayed put, shearing the mesh into flat wedges off both sides
    // of the peak (the "triangles" on iPad).
    float2 chopOffset = etaGrad * chop * saturate(abs(eta) * 2.0);
    float maxChopOffset = 0.5 * abs(eta);
    return chopOffset * min(1.0, maxChopOffset / max(length(chopOffset), 1e-4));
}

#endif
