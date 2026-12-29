using System.Numerics;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.SSDIndicator;
using Robust.Shared.Map;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    // The first deck has a 9x9 interior. Offsets are measured from the entry marker, never world axes.
    private EntityCoordinates Deck(Lesson lesson, int east, int north) =>
        Transform(lesson.Points[RMCTrainingPoint.Entry]).Coordinates
            .Offset(new Vector2(east, north));

    private EntityUid Place(Lesson lesson, string prototype, int east, int north)
    {
        var item = SpawnAtPosition(prototype, Deck(lesson, east, north));
        Mark(lesson, item);
        return item;
    }

    private EntityUid StudentDummy(Lesson lesson, int east, int north, string name, string prototype = "CMMobHuman")
    {
        var mob = Place(lesson, prototype, east, north);
        PrepareDummy(mob, name);
        return mob;
    }

    private void PrepareDummy(EntityUid mob, string name)
    {
        // An actor without a session is expected here. It should neither signal a disconnect nor fall asleep.
        RemComp<SSDIndicatorComponent>(mob);
        RemComp<TacticalMapTrackedComponent>(mob);
        _meta.SetEntityName(mob, Loc.GetString(name));
    }

    private void ChangeStep(Lesson lesson, Stage stage)
    {
        // Only server-owned exercises may loop. A transition also invalidates delayed Ready messages.
        lesson.Index = Array.FindIndex(lesson.Course.Steps, step => step.Kind == stage);
        EnterStep(lesson);
    }
}
