using System;
using UnityEngine;

namespace GnarShredder.WaveLab
{
    public sealed class BreakerClassifier
    {
        private const float ActiveEnergyRate = 0.2f;
        private const float CollapsingEnergyRate = 0.1f;
        private readonly BreakerParameters _parameters;

        public BreakerClassifier()
            : this(BreakerParameters.Default)
        {
        }

        public BreakerClassifier(BreakerParameters parameters)
        {
            _parameters = parameters;
        }

        public BreakerCellState Advance(BreakerCellState state, BreakerInputs inputs, float deltaTime)
        {
            if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            }

            var strong = inputs.WaveHeightDepthRatio >= _parameters.OnsetRatio &&
                         inputs.FrontFaceSlope >= _parameters.OnsetSlope &&
                         inputs.FroudeNumber >= _parameters.OnsetFroude;
            var weakExit = inputs.WaveHeightDepthRatio < _parameters.ExitRatio;

            switch (state.Phase)
            {
                case BreakerPhase.None:
                    return strong
                        ? new BreakerCellState(BreakerPhase.Onset, 0f, 0f, 1, 0, inputs.Direction)
                        : BreakerCellState.None;

                case BreakerPhase.Onset:
                {
                    var onsetTicks = strong ? state.OnsetTicks + 1 : state.OnsetTicks;
                    var exitTicks = !strong && weakExit ? state.ExitTicks + 1 : 0;
                    if (onsetTicks >= _parameters.OnsetTicks)
                    {
                        return new BreakerCellState(
                            BreakerPhase.Active,
                            0f,
                            Mathf.Max(state.RollerEnergy, _parameters.ExitRollerEnergy),
                            onsetTicks,
                            0,
                            inputs.Direction);
                    }

                    return exitTicks >= _parameters.ExitTicks
                        ? BreakerCellState.None
                        : new BreakerCellState(
                            BreakerPhase.Onset,
                            state.PhaseAge + deltaTime,
                            state.RollerEnergy,
                            onsetTicks,
                            exitTicks,
                            state.Direction);
                }

                case BreakerPhase.Active:
                {
                    var age = state.PhaseAge + deltaTime;
                    var energy = state.RollerEnergy + Severity(inputs) * ActiveEnergyRate * deltaTime;
                    return age >= _parameters.ActiveDuration
                        ? new BreakerCellState(BreakerPhase.Collapsing, 0f, energy, 0, 0, state.Direction)
                        : new BreakerCellState(BreakerPhase.Active, age, energy, 0, 0, state.Direction);
                }

                case BreakerPhase.Collapsing:
                {
                    var age = state.PhaseAge + deltaTime;
                    var energy = state.RollerEnergy + Severity(inputs) * CollapsingEnergyRate * deltaTime;
                    return age >= _parameters.CollapsingDuration
                        ? new BreakerCellState(BreakerPhase.Bore, 0f, energy, 0, 0, state.Direction)
                        : new BreakerCellState(BreakerPhase.Collapsing, age, energy, 0, 0, state.Direction);
                }

                case BreakerPhase.Bore:
                {
                    var energy = Decay(state.RollerEnergy, deltaTime, _parameters.RollerHalfLife);
                    var exitTicks = weakExit && energy < _parameters.ExitRollerEnergy ? state.ExitTicks + 1 : 0;
                    return exitTicks >= _parameters.ExitTicks
                        ? new BreakerCellState(BreakerPhase.Dissipated, 0f, energy, 0, 0, state.Direction)
                        : new BreakerCellState(
                            BreakerPhase.Bore,
                            state.PhaseAge + deltaTime,
                            energy,
                            0,
                            exitTicks,
                            state.Direction);
                }

                case BreakerPhase.Dissipated:
                {
                    var energy = Decay(state.RollerEnergy, deltaTime, _parameters.RollerHalfLife);
                    var exitTicks = weakExit ? state.ExitTicks + 1 : 0;
                    return exitTicks >= _parameters.ExitTicks
                        ? BreakerCellState.None
                        : new BreakerCellState(
                            BreakerPhase.Dissipated,
                            state.PhaseAge + deltaTime,
                            energy,
                            0,
                            exitTicks,
                            state.Direction);
                }

                default:
                    return BreakerCellState.None;
            }
        }

        private float Severity(BreakerInputs inputs)
        {
            var ratio = Mathf.Max(0f, inputs.WaveHeightDepthRatio - _parameters.OnsetRatio);
            var slope = Mathf.Max(0f, inputs.FrontFaceSlope - _parameters.OnsetSlope);
            var froude = Mathf.Max(0f, inputs.FroudeNumber - _parameters.OnsetFroude);
            return Mathf.Clamp01((ratio + slope + froude) / 3f);
        }

        private static float Decay(float energy, float deltaTime, float halfLife)
        {
            return energy * Mathf.Pow(0.5f, deltaTime / halfLife);
        }
    }
}
