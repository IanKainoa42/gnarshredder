using System;

namespace GnarShredder.WaveLab
{
    public sealed class ConservationLedger
    {
        public ConservationLedger(double initialDomainVolume)
        {
            ValidateNonNegative(initialDomainVolume, nameof(initialDomainVolume));
            InitialDomainVolume = initialDomainVolume;
            LastDomainVolume = initialDomainVolume;
        }

        public double InitialDomainVolume { get; }

        public double BoundaryInflow { get; private set; }

        public double SpongeOutflow { get; private set; }

        public double ShorelineOutflow { get; private set; }

        public double LastDomainVolume { get; private set; }

        public double TotalOutflow => SpongeOutflow + ShorelineOutflow;

        public void RecordBoundaryInflow(double volume)
        {
            ValidateNonNegative(volume, nameof(volume));
            BoundaryInflow += volume;
        }

        public void RecordSpongeOutflow(double volume)
        {
            ValidateNonNegative(volume, nameof(volume));
            SpongeOutflow += volume;
        }

        public void RecordShorelineOutflow(double volume)
        {
            ValidateNonNegative(volume, nameof(volume));
            ShorelineOutflow += volume;
        }

        public void RecordDomainVolume(double volume)
        {
            ValidateNonNegative(volume, nameof(volume));
            LastDomainVolume = volume;
        }

        public double RelativeError(double domainVolume)
        {
            ValidateNonNegative(domainVolume, nameof(domainVolume));
            LastDomainVolume = domainVolume;

            var imbalance = domainVolume - InitialDomainVolume - BoundaryInflow + TotalOutflow;
            var scale = Math.Max(1d, Math.Max(Math.Abs(BoundaryInflow), InitialDomainVolume));
            return Math.Abs(imbalance) / scale;
        }

        private static void ValidateNonNegative(double value, string parameterName)
        {
            if (value < 0d || double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(parameterName);
            }
        }
    }
}
