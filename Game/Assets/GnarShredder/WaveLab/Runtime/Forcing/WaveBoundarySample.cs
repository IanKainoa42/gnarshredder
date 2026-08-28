namespace GnarShredder.WaveLab
{
    public readonly struct WaveBoundarySample
    {
        public WaveBoundarySample(float surfaceElevation, float normalVelocity, float envelope, float phase)
        {
            SurfaceElevation = surfaceElevation;
            NormalVelocity = normalVelocity;
            Envelope = envelope;
            Phase = phase;
        }

        public float SurfaceElevation { get; }

        public float NormalVelocity { get; }

        public float Envelope { get; }

        public float Phase { get; }
    }
}
