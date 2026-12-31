namespace Content.Server._RMC14.Onboarding;

internal enum RMCWardPhase : byte
{
    Normal,
    Resupply,
    MassCasualty,
}

/// <summary>The two cooldowns are independent. Resupply is rolled before, mass casualty after the wave increment.</summary>
internal sealed class RMCWardSchedule
{
    private static readonly float[] SeverityLevels = [1.5f, 3, 4, 5, 6, 9, 12];
    private int _severity;
    private int _lastResupply = 1;
    private int _lastMass = 1;
    public int Wave { get; private set; }
    public float Severity => SeverityLevels[_severity];
    public RMCWardPhase Phase { get; private set; }

    public RMCWardPhase Next(bool resupply, bool mass, bool harder)
    {
        if (Phase == RMCWardPhase.MassCasualty)
        {
            _severity = harder ? 2 : 1;
            _lastResupply = Wave;
            return Phase = RMCWardPhase.Resupply;
        }

        if (Phase != RMCWardPhase.Resupply && resupply && Wave >= _lastResupply + 5)
        {
            _lastResupply = Wave;
            return Phase = RMCWardPhase.Resupply;
        }

        Wave++;
        Phase = RMCWardPhase.Normal;
        if (mass && Wave >= _lastMass + 5)
        {
            _lastMass = Wave;
            Phase = RMCWardPhase.MassCasualty;
            _severity += 2;
        }
        else if (harder && Wave > 2)
            _severity++;

        _severity = Math.Min(_severity, SeverityLevels.Length - 1);
        return Phase;
    }
}
