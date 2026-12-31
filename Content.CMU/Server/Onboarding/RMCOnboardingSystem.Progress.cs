// CMU14: RuCM A.R.E.S. training.
using System.IO;
using Content.Shared._RMC14.Onboarding;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private IResourceManager _resources = default!;

    // Cosmetic, server-local completion marks. They never grant role access or play time.
    private readonly Dictionary<NetUserId, HashSet<RMCOnboardingTrack>> _completed = new();

    private static ResPath ProgressPath(NetUserId user, RMCOnboardingTrack track) =>
        new($"/ares/{user.UserId:N}/{track.Key()}-v{Courses[track].Version}");

    private HashSet<RMCOnboardingTrack> GetProgress(NetUserId user)
    {
        if (_completed.TryGetValue(user, out var completed))
            return completed;

        completed = _completed[user] = new();
        try
        {
            foreach (var track in RMCOnboardingTracks.Default)
            {
                if (_resources.UserData.Exists(ProgressPath(user, track)))
                    completed.Add(track);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Cannot read A.R.E.S. progress: {e.Message}");
        }

        return completed;
    }

    private void MarkCompleted(Lesson lesson)
    {
        var user = lesson.Player.UserId;
        if (!GetProgress(user).Add(lesson.Track))
            return;

        try
        {
            var path = ProgressPath(user, lesson.Track);
            _resources.UserData.CreateDir(path.Directory);
            using var file = _resources.UserData.Open(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Cannot store A.R.E.S. progress: {e.Message}");
            _chat.DispatchServerMessage(lesson.Player, Loc.GetString("rmc-onboarding-progress-session-only"));
        }
    }
}
