// CMU14: RuCM A.R.E.S. training.
using System.Threading.Tasks;
using Content.Server.Corvax.TTS;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Corvax.TTS;

namespace Content.Server._RMC14.Onboarding;

public sealed partial class RMCOnboardingSystem
{
    [Dependency] private TTSSystem _tts = default!;
    private uint _playbackId;

    private sealed class Speech(bool enabled)
    {
        public bool Enabled = enabled;
        public bool Warned;
        public uint Generation;
        public bool Generating;
        public TimeSpan Deadline;
        public uint Playback;
    }

    private void InitializeNarration()
    {
        SubscribeNetworkEvent<TTSPlaybackFinishedEvent>(OnPlaybackFinished);
    }

    // Only the current instruction is relevant. Superseding a pending synthesis, missing
    // audio or losing a playback acknowledgement must never block a practical exercise.
    private void Narrate(Lesson lesson)
    {
        var speech = lesson.Speech;
        speech.Playback = 0;
        speech.Generating = speech.Enabled;
        var generation = ++speech.Generation;
        if (!speech.Enabled)
            return;

        speech.Deadline = _timing.RealTime + TimeSpan.FromSeconds(8);
        _ = Synthesize(lesson, generation);
    }

    private void UpdateSpeech(Lesson lesson)
    {
        var speech = lesson.Speech;
        if ((speech.Generating || speech.Playback != 0) && _timing.RealTime > speech.Deadline)
            VoiceUnavailable(lesson);
    }

    private async Task Synthesize(Lesson lesson, uint generation)
    {
        var speech = lesson.Speech;
        byte[]? data;
        try
        {
            data = await _tts.SynthesizeInstructor(Loc.GetString($"rmc-onboarding-step-{lesson.Current.Key}-text"));
        }
        catch (Exception e)
        {
            Log.Warning($"A.R.E.S. speech unavailable: {e.Message}");
            data = null;
        }

        if (generation != speech.Generation || !speech.Generating)
            return;

        speech.Generating = false;
        if (data is not { Length: >= 12 and <= 8388608 } audio || _timing.RealTime > speech.Deadline)
        {
            VoiceUnavailable(lesson);
            return;
        }

        if (++_playbackId == 0)
            _playbackId++;
        speech.Playback = _playbackId;
        speech.Deadline = _timing.RealTime + TimeSpan.FromSeconds(30);
        RaiseNetworkEvent(new RMCOnboardingNarrationEvent(lesson.Token, speech.Playback, audio), lesson.Player.Channel);
    }

    private void OnPlaybackFinished(TTSPlaybackFinishedEvent ev, EntitySessionEventArgs args)
    {
        if (ev.PlaybackId == 0 || ev.SourceUid != null ||
            !_sessions.TryGetValue(args.SenderSession.UserId, out var lesson) ||
            lesson.Speech.Playback != ev.PlaybackId)
            return;

        lesson.Speech.Playback = 0;
        if (!ev.Played)
            VoiceUnavailable(lesson);
    }

    private void VoiceUnavailable(Lesson lesson)
    {
        var speech = lesson.Speech;
        speech.Playback = 0;
        speech.Generating = false;
        if (speech.Warned)
            return;

        speech.Warned = true;
        _chat.DispatchServerMessage(lesson.Player, Loc.GetString("rmc-onboarding-text-only"));
    }
}
