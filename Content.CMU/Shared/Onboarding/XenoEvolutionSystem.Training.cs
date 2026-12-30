using Content.Shared._RMC14.Onboarding;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem
{
    /// <summary>Open the usual picker only when the isolated larva reaches the exercise.</summary>
    public void CMUPrepareTrainingEvolution(Entity<CMUTrainingLarvaComponent> student, List<EntProtoId> choices)
    {
        var evolution = EnsureComp<XenoEvolutionComponent>(student.Owner);
        evolution.EvolvesTo = choices;
        evolution.Max = evolution.Points = 60;
        evolution.PointsPerSecond = evolution.EarlyPointsPerSecond = 0;
        evolution.RequiresGranter = false;
        evolution.CanEvolveWithoutGranter = true;
        evolution.GotPopup = true;
        Dirty(student.Owner, evolution);
    }
}
