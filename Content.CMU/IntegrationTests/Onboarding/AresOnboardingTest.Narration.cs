// CMU14: RuCM A.R.E.S. training.
using System.Reflection;
using Content.IntegrationTests.Fixtures;
using ClientTTS = Content.Client.Corvax.TTS.TTSSystem;
using Content.Server.Corvax.TTS;
using Content.Shared._RMC14.Onboarding;
using Content.Shared.Corvax.CCCVars;
using Content.Shared.Corvax.TTS;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests._RMC14;

[EnsureCVar(Side.Server, typeof(CCCVars), nameof(CCCVars.TTSEnabled), false)]
public sealed partial class AresOnboardingTest
{
    // Match CMUTTSPreviewDeliveryTest: the content really synthesizes through the queue,
    // transmits privately and decodes WAV, but the provider never needs an API key or HTTP.
    private static byte[] SilentWav()
    {
        var data = new byte[48044];
        using var buffer = new System.IO.MemoryStream(data);
        using var writer = new System.IO.BinaryWriter(buffer);
        writer.Write("RIFF"u8);
        writer.Write((uint) data.Length - 8);
        writer.Write("WAVEfmt "u8);
        writer.Write(16u);
        writer.Write((ushort) 1);
        writer.Write((ushort) 1);
        writer.Write(24000u);
        writer.Write(48000u);
        writer.Write((ushort) 2);
        writer.Write((ushort) 16);
        writer.Write("data"u8);
        writer.Write((uint) data.Length - 44);
        return data;
    }

    private AresLessonProbeSystem Probe => Client.System<AresLessonProbeSystem>();

    private Func<Task>? _restoreSpeech;
    private readonly List<(string Speaker, string Text)> _requests = new();

    private async Task UseOfflineSpeech(Func<int, Task<byte[]?>>? reply = null)
    {
        var audio = SilentWav();
        var synthesizer = Server.System<TTSSystem>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var provider = typeof(TTSSystem).GetField("_speechQueue", flags)!;
        var catalog = typeof(TTSSystem).GetField("_catalogLoaded", flags)!;
        var previousQueue = provider.GetValue(synthesizer);
        var previousCatalog = catalog.GetValue(synthesizer);
        var volume = Client.CfgMan.GetCVar(CCCVars.TTSVolume);
        var voice = Client.CfgMan.GetCVar(Content.Shared._RMC14.CCVar.RMCCVars.RMCOnboardingVoice);
        _requests.Clear();
        var fake = new CMUTTSSynthesisQueue((speaker, text, _) =>
        {
            _requests.Add((speaker, text));
            return reply?.Invoke(_requests.Count) ?? Task.FromResult<byte[]?>(audio);
        }, () => TimeSpan.Zero);

        _restoreSpeech = async () =>
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCCVars.TTSEnabled, false);
                provider.SetValue(synthesizer, previousQueue);
                catalog.SetValue(synthesizer, previousCatalog);
            });
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(CCCVars.TTSVolume, volume);
                Client.CfgMan.SetCVar(Content.Shared._RMC14.CCVar.RMCCVars.RMCOnboardingVoice, voice);
                Probe.Audio.Clear();
                Probe.Streams = null;
            });
        };
        await Server.WaitPost(() =>
        {
            provider.SetValue(synthesizer, fake);
            catalog.SetValue(synthesizer, true);
            Server.CfgMan.SetCVar(CCCVars.TTSEnabled, true);
        });
        await Client.WaitPost(() =>
        {
            Client.CfgMan.SetCVar(CCCVars.TTSVolume, 1f);
            Probe.Audio.Clear();
            Probe.Streams = (System.Collections.IDictionary) typeof(ClientTTS).GetField("_streams", flags)!
                .GetValue(Client.System<ClientTTS>())!;
            Probe.SawDecodedAudio = false;
        });
    }

    private async Task CheckNarration(string key, int index)
    {
        // The task and its WAV travel in separate messages. Allow the in-process client to
        // receive both before checking the exact count, token, speaker, text and payload.
        for (var tick = 0; tick < 24 && Probe.Audio.Count < index; tick += 2)
            await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_requests, Has.Count.EqualTo(index), key);
            Assert.That(_requests[^1].Speaker, Is.EqualTo("glados"), key);
            Assert.That(_requests[^1].Text, Is.EqualTo(Loc.GetString($"rmc-onboarding-step-{key}-text")), key);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(Probe.Audio, Has.Count.EqualTo(index), key);
            Assert.That(Probe.Audio[^1].Token, Is.EqualTo(Probe.Current!.Token), key);
            Assert.That(Probe.Audio[^1].Data.Length, Is.EqualTo(48044), key);
        });
    }

    [TestCase(RMCOnboardingTrack.FullNewbie, "welcome")]
    [TestCase(RMCOnboardingTrack.MilitaryEquipment, "military-cryo")]
    [TestCase(RMCOnboardingTrack.Medical, "medical-welcome")]
    [TestCase(RMCOnboardingTrack.Drone, "drone-welcome")]
    [TestCase(RMCOnboardingTrack.Predalien, "pred-welcome")]
    [TestCase(RMCOnboardingTrack.Requisitions, "req-desk")]
    [TestCase(RMCOnboardingTrack.Corpsman, "ward-prep")]
    [TestCase(RMCOnboardingTrack.Deployment, "landing-roster")]
    [TestCase(RMCOnboardingTrack.Tactics, "tactics-kit")]
    [TestCase(RMCOnboardingTrack.ZLevels, "z-brief")]
    [TestCase(RMCOnboardingTrack.Engineering, "engineer-kit")]
    [TestCase(RMCOnboardingTrack.HiveLife, "hive-birth")]
    [TestCase(RMCOnboardingTrack.CombatCastes, "castes-intro")]
    public async Task PrivateNarrationRepeatAndMute(RMCOnboardingTrack track, string first)
    {
        await UseOfflineSpeech();
        await StartCourse(track, true);
        // Exercise the controls during the 4 s introduction, including the ticks spent in Click.
        await AdvanceTime(0.2);
        await CheckNarration(first, 1);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Probe.Audio[0].Data, Is.EqualTo(SilentWav()));
            Assert.That(Probe.SawDecodedAudio, Is.True, "WAV never reached the client audio stream");
        });
        await Click(TaskPanel.FindControl<Button>("RepeatButton"));
        await AdvanceTime(0.2);
        await CheckNarration(first, 2);
        await Client.WaitAssertion(() =>
            Assert.That(Probe.Audio[1].PlaybackId, Is.Not.EqualTo(Probe.Audio[0].PlaybackId)));
        await Click(TaskPanel.FindControl<Button>("VoiceButton"));
        await AdvanceTime(0.25);
        await Click(TaskPanel.FindControl<Button>("RepeatButton"));
        await Client.WaitAssertion(() =>
        {
            Assert.That(Probe.Current!.Voice, Is.False);
            Assert.That(Probe.Current.Key, Is.EqualTo(first));
            Assert.That(Probe.Audio, Has.Count.EqualTo(2));
            Assert.That(Probe.Streams!.Count, Is.Zero);
        });
        await ExitLesson();
        await Pair.RunTicksSync(18);
    }

    [Test]
    public async Task DelayedVoiceCannotReplaceTheNextInstruction()
    {
        var pending = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await UseOfflineSpeech(i => i == 1 ? pending.Task : Task.FromResult<byte[]?>(SilentWav()));
        await StartCourse(RMCOnboardingTrack.FullNewbie, true);
        await CheckStep("welcome", 1, 12, true);
        await CheckStep("move", 2, 12);
        await Server.WaitPost(() => pending.SetResult(SilentWav()));
        await AdvanceTime(1);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Probe.Audio, Has.Count.EqualTo(1));
            Assert.That(Probe.Audio.Single().Token, Is.EqualTo(Probe.Current!.Token));
        });
        await ExitLesson();
        await Pair.RunTicksSync(18);
    }

    [Test]
    public async Task StaleControlsCannotAdvanceAnotherStepOrStartAnotherRoom()
    {
        var room = await StartCourse(RMCOnboardingTrack.FullNewbie);
        var token = Probe.Current!.Token;
        await Client.WaitPost(() =>
        {
            foreach (var action in new[] { (RMCOnboardingAction)3, (RMCOnboardingAction)5 })
                CEntMan.EntityNetManager.SendSystemNetworkMessage(new RMCOnboardingActionEvent(token, action));
        });
        await Pair.RunTicksSync(15);
        await CheckStep("welcome", 1, 12, true);
        await CheckStep("move", 2, 12);
        Assert.That(Probe.Current!.Token, Is.Not.EqualTo(token));
        await Client.WaitPost(() =>
        {
            foreach (var action in Enum.GetValues<RMCOnboardingAction>())
                CEntMan.EntityNetManager.SendSystemNetworkMessage(new RMCOnboardingActionEvent(token, action));
            CEntMan.EntityNetManager.SendSystemNetworkMessage(new TTSPlaybackFinishedEvent(1, null, true));
        });
        await Pair.RunTicksSync(16);
        await CheckStep("move", 2, 12);
        await Server.WaitAssertion(() => Assert.That(Xform(Student).MapID, Is.EqualTo(room)));
        await ExitLesson();
        await Pair.RunTicksSync(20);
    }
}

public sealed class AresLessonProbeSystem : EntitySystem
{
    public readonly List<RMCOnboardingNarrationEvent> Audio = new();
    public RMCOnboardingTaskEvent? Current;
    public bool SawDecodedAudio;
    public System.Collections.IDictionary? Streams;

    public override void Update(float frameTime)
    {
        if (Streams is { Count: > 0 })
            SawDecodedAudio = true;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RMCOnboardingTaskEvent>(task => Current = task);
        SubscribeNetworkEvent<RMCOnboardingClosedEvent>(_ => Current = null);
        SubscribeNetworkEvent<RMCOnboardingNarrationEvent>(clip => Audio.Add(clip));
    }
}
