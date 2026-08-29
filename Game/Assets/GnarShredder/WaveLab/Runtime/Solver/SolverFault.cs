namespace GnarShredder.WaveLab
{
    public enum SolverFaultCode
    {
        None = 0,
        NonFiniteState = 1,
        NegativeDepth = 2,
        StabilityLimit = 3
    }

    public readonly struct SolverFault
    {
        public SolverFault(SolverFaultCode code, int cellX, int cellZ, int requiredSubsteps)
        {
            Code = code;
            CellX = cellX;
            CellZ = cellZ;
            RequiredSubsteps = requiredSubsteps;
        }

        public SolverFaultCode Code { get; }

        public int CellX { get; }

        public int CellZ { get; }

        public int RequiredSubsteps { get; }

        public bool HasFault => Code != SolverFaultCode.None;

        public static SolverFault None => new SolverFault(SolverFaultCode.None, -1, -1, 0);
    }
}
