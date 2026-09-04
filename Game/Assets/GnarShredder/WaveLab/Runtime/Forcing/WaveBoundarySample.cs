namespace GnarShredder.WaveLab
{
    public readonly struct WaveBoundarySample
    {
        public WaveBoundarySample(float surfaceElevation, float normalVelocity, float envelope, float phase, float normalAcceleration = 0f)
        {
            SurfaceElevation = surfaceElevation;
            NormalVelocity = normalVelocity;
            Envelope = envelope;
            Phase = phase;
            NormalAcceleration = normalAcceleration;
        }

        public float SurfaceElevation { get; }

        public float NormalVelocity { get; }

        public float Envelope { get; }

        public float Phase { get; }

        /// <summary>Time derivative of <see cref="NormalVelocity"/>: the
        /// incident wave's depth-averaged acceleration, which the dispersion
        /// solve prescribes on the paddle row.</summary>
        public float NormalAcceleration { get; }
    }
}
