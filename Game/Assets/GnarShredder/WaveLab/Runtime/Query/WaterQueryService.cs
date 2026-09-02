using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace GnarShredder.WaveLab
{
    public sealed class WaterQueryService
    {
        private readonly WaveGridDescriptor _grid;
        private readonly WaveFieldSnapshot _snapshot;
        private bool _refreshInFlight;
        private float _pendingSimTime = float.NaN;

        public WaterQueryService(WaveGridDescriptor grid, WaveFieldSnapshot snapshot)
        {
            _grid = grid;
            _snapshot = snapshot;
            Cache = new WaveFieldCache(grid);
        }

        public WaveFieldCache Cache { get; }

        public WaveGridDescriptor Grid => _grid;

        /// <summary>
        /// Kicks one asynchronous readback of the wave field into <see cref="Cache"/>.
        /// Call once per frame; overlapping calls while a readback is in flight are ignored.
        /// </summary>
        /// <param name="simTime">Current simulation time; consecutive refreshes use it to
        /// derive the surface's vertical velocity. NaN disables the derivative.</param>
        public void Refresh(float simTime = float.NaN)
        {
            if (_refreshInFlight || !_snapshot.IsValid)
            {
                return;
            }

            _refreshInFlight = true;
            _pendingSimTime = simTime;
            ReadbackAll(
                (hydrodynamics, bathymetry, breakers, rollers) =>
                {
                    Cache.Store(hydrodynamics, bathymetry, breakers, rollers, _pendingSimTime);
                    _refreshInFlight = false;
                },
                () => _refreshInFlight = false);
        }

        /// <summary>
        /// Synchronous sample from the cached wave field. Returns false until the
        /// first <see cref="Refresh"/> completes or when the position is outside the domain.
        /// </summary>
        public bool TrySample(Vector2 position, out WaveSample sample)
        {
            sample = Cache.Sample(position);
            return sample.IsValid;
        }

        public void RequestSamples(IReadOnlyList<Vector2> positions, Action<IReadOnlyList<WaveSample>> callback)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            var copiedPositions = new Vector2[positions.Count];
            for (var index = 0; index < positions.Count; index++)
            {
                copiedPositions[index] = positions[index];
            }

            var samples = new WaveSample[copiedPositions.Length];
            if (!_snapshot.IsValid)
            {
                FillInvalid(samples);
                callback(samples);
                return;
            }

            ReadbackAll(
                (hydrodynamics, bathymetry, breakers, rollers) =>
                {
                    for (var index = 0; index < copiedPositions.Length; index++)
                    {
                        samples[index] = WaveFieldCache.Sample(
                            _grid, copiedPositions[index], hydrodynamics, bathymetry, breakers, rollers);
                    }
                    callback(samples);
                },
                () =>
                {
                    FillInvalid(samples);
                    callback(samples);
                });
        }

        private void ReadbackAll(Action<Vector4[], float[], Vector4[], float[]> onComplete, Action onError)
        {
            // Each nested request re-validates its texture: a simulation reset can
            // destroy the snapshot's RenderTextures while a chain is in flight.
            if (_snapshot.Hydrodynamics == null)
            {
                onError();
                return;
            }

            AsyncGPUReadback.Request(_snapshot.Hydrodynamics, 0, request =>
            {
                if (request.hasError || _snapshot.Bathymetry == null)
                {
                    onError();
                    return;
                }

                var hydrodynamics = request.GetData<Vector4>().ToArray();
                AsyncGPUReadback.Request(_snapshot.Bathymetry, 0, bathymetryRequest =>
                {
                    if (bathymetryRequest.hasError || _snapshot.BreakerState == null)
                    {
                        onError();
                        return;
                    }

                    var bathymetry = bathymetryRequest.GetData<float>().ToArray();
                    AsyncGPUReadback.Request(_snapshot.BreakerState, 0, breakerRequest =>
                    {
                        if (breakerRequest.hasError || _snapshot.RollerEnergy == null)
                        {
                            onError();
                            return;
                        }

                        var breakers = breakerRequest.GetData<Vector4>().ToArray();
                        AsyncGPUReadback.Request(_snapshot.RollerEnergy, 0, rollerRequest =>
                        {
                            if (rollerRequest.hasError)
                            {
                                onError();
                                return;
                            }

                            var rollers = rollerRequest.GetData<float>().ToArray();
                            onComplete(hydrodynamics, bathymetry, breakers, rollers);
                        });
                    });
                });
            });
        }

        private static void FillInvalid(IList<WaveSample> samples)
        {
            for (var index = 0; index < samples.Count; index++)
            {
                samples[index] = WaveSample.Invalid;
            }
        }
    }
}
