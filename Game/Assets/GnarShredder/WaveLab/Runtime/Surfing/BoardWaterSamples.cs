using System;
using System.Collections.Generic;

namespace GnarShredder.WaveLab
{
    public readonly struct BoardWaterSamples
    {
        private readonly WaveSample[] _samples;

        public BoardWaterSamples(IReadOnlyList<WaveSample> samples, float sampledAt)
        {
            if (samples == null || samples.Count != 5)
            {
                throw new ArgumentException("A surfboard requires exactly five hull water samples.", nameof(samples));
            }

            _samples = new WaveSample[5];
            for (var index = 0; index < _samples.Length; index++)
            {
                _samples[index] = samples[index];
            }
            SampledAt = sampledAt;
        }

        public int Count => _samples == null ? 0 : _samples.Length;
        public float SampledAt { get; }
        public WaveSample this[int index] => _samples[index];

        public bool IsFresh(float now, float maximumAge)
        {
            if (_samples == null || maximumAge <= 0f || now < SampledAt || now - SampledAt > maximumAge)
            {
                return false;
            }
            for (var index = 0; index < _samples.Length; index++)
            {
                if (!_samples[index].IsValid)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
