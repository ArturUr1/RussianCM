// CMU14: RuCM A.R.E.S. training.
using Content.Client._RMC14.Onboarding;
using Content.Client.Chat.Managers;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Fireman;
using Content.Shared._RMC14.Onboarding;
using Content.Shared._RMC14.Vendors;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Input;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests._RMC14;

[TestFixture, NonParallelizable]
public sealed partial class AresOnboardingTest : GameTest
{
    // Each run switches between the real lobby and an ephemeral training character.
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, DummyTicker = false };

    [SetUp]
    public async Task EnableLessons()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingEnabled, true));
        await Pair.RunTicksSync(16);
    }

    [TearDown]
    public async Task ResetTestConfig()
    {
        if (Pair == null)
            return;
        _verifyEveryClip = false;
        if (_restoreSpeech != null)
        {
            await _restoreSpeech();
            _restoreSpeech = null;
        }
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingEnabled, true));
    }

    private async Task Click(Control button)
    {
        await SendClick(Client, button);
        await Pair.RunTicksSync(12);
    }

    private static async Task SendClick(Robust.UnitTesting.RobustIntegrationTest.ClientIntegrationInstance client, Control button)
    {
        var position = new ScreenCoordinates(button.GlobalPixelPosition, button.Root!.Window!.Id);
        foreach (var key in new[] { BoundKeyState.Down, BoundKeyState.Up })
            await client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick,
                key, position, true, default, default));
    }

    private Task ExitLesson() => SendClick(Client, TaskPanel.FindControl<Button>("ExitButton"));

    [Test]
    public async Task RequiredPrototypesResolve()
    {
        string[] ids =
        [
            "CMUOnboardingInstructor", "CMUOnboardingFood", "CMUOnboardingGear", "CMUOnboardingWeapons",
            "CMUOnboardingPod", "CMUOnboardingDrone", "CMMarineProteinBar", "CMMobHuman", "CMSatchelMarine",
            "AU14SkillPresetPlatoonRifleman", "RMCPouchFlareFilled", "CMFlare", "CMMagazineRifleM54C",
            "RMCWeaponRifleM54C", "CMUOnboardingBicaridine", "CMUOnboardingKelotane", "CMUOnboardingTramadol",
            "AU14HemostaticGauze", "RMCM5Bayonet", "CMTable",
            "CMUOnboardingHive", "CMUOnboardingPlayerDrone", "CMUOnboardingPredalien",
            "CMUOnboardingMorpher", "CMUOnboardingParasite", "CMUOnboardingCounter",
            "CMUOnboardingReqAttachments", "CMUOnboardingReqGear", "CMUOnboardingReqAmmo",
            "CMUOnboardingMedicalGear", "CMUOnboardingMedicalStock", "CMUOnboardingStretcher",
            "CMUOnboardingParcel", "AU14SkillPresetPlatoonHospitalCorpsman", "CMUYautjaBracer",
            "CMUMobYautja", "WallXenoResin", "XenoHiveWeedsSource", "RMCSurgicalTray",
            "RMCLightFixtureDoubleAlwaysPoweredOffset", "CMWallReinforcedHeavyAlmayer", "CMTableAlmayer",
            "RMCLightFixtureSmallRedAlwaysPoweredOffset", "RMCWindowReinforcedAIHullBlack",
        ];
        await Server.WaitAssertion(() =>
        {
            var missing = ids.Where(id => !SProtoMan.HasIndex<EntityPrototype>(id)).ToArray();
            Assert.That(missing, Is.Empty, string.Join(", ", missing));

            // A rack may exist while an unvisited section references a loadout instead of a vendable item.
            foreach (var id in ids)
            {
                var proto = SProtoMan.Index<EntityPrototype>(id);
                if (!proto.TryComp(out CMAutomatedVendorComponent? vendor, SEntMan.ComponentFactory))
                    continue;

                var entries = vendor.Sections.SelectMany(section => section.Entries).ToArray();
                Assert.That(entries, Is.Not.Empty, id);
                foreach (var entry in entries)
                    Assert.That(SProtoMan.HasIndex(entry.Id), Is.True, $"{id} cannot vend {entry.Id}");
            }
        });
    }

    [Test]
    public async Task BasicCourseFromLobbyToCompletion()
    {
        var room = await StartAssessedCourse(RMCOnboardingTrack.FullNewbie, true);
        await CheckStep("welcome", 1, 12, true);
        await CheckCue<RichTextLabel>();
        await CheckStep("move", 2, 12);
        await Walk(MoveButtons.Up, 0.88f);
        await CheckStep("switch-hands", 3, 12);
        await CheckCue<HandButton>();
        await Press(ContentKeyFunctions.SwapHands);
        await CheckStep("satchel", 4, 12);
        var satchel = await PickUp("CMSatchelMarine");
        await CheckStep("satchel", 4, 12);
        await CheckCue<SlotButton>();
        await Press(ContentKeyFunctions.SmartEquipBackpack);
        await CheckStep("say-nearby", 5, 12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryGetSlotEntity(Student, "back", out var worn), Is.True);
            Assert.That(worn, Is.EqualTo(satchel));
        });
        await CheckCue<Control>();
        var chat = Client.ResolveDependency<IChatManager>();
        await Client.WaitPost(() => chat.SendMessage("Training.", ChatSelectChannel.Local));
        await CheckStep("intents", 6, 12, true);
        await CheckStep("help-mode", 7, 12);
        await CheckCue<ActionButton>();
        await ToggleCombat(false);
        await CheckStep("help", 8, 12);
        await Walk(MoveButtons.Up, 1.35f);

        EntityUid dummy = default;
        await Server.WaitAssertion(() =>
        {
            dummy = FindItem("CMMobHuman");
            Interact.UserInteraction(Student, Xform(Student).Coordinates, Student);
        });
        await AdvanceTime(0.5);
        await CheckStep("help", 8, 12);
        await Press(EngineKeyFunctions.Use, dummy);
        await CheckStep("shove", 9, 12);
        await CheckCue<ActionButton>();
        await ToggleCombat(true);
        var melee = Server.System<SharedMeleeWeaponSystem>();
        // The normal RuCM disarm rolls for a knockdown. A failed shove must not pass.
        for (var retry = 0; retry < 64 && Probe.Current?.Key == "shove"; retry++)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(melee.TryGetWeapon(Student, out var weapon, out var component), Is.True);
                Assert.That(melee.AttemptDisarmAttack(Student, weapon, component!, dummy), Is.True);
            });
            await AdvanceTime(1.25);
        }
        await CheckStep("grab", 10, 12);
        var pulling = Server.System<PullingSystem>();
        await Server.WaitAssertion(() => Assert.That(pulling.TogglePull((dummy, null), Student), Is.True));
        await AdvanceTime(3);
        await CheckStep("grab", 10, 12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(pulling.GetPulling(Student), Is.EqualTo(dummy));
            Assert.That(pulling.TogglePull((dummy, null), Student), Is.True);
            Assert.That(SEntMan.GetComponent<CanFiremanCarryComponent>(Student).AggressiveGrab, Is.True);
        });
        await CheckStep("punch", 11, 12);
        await AdvanceTime(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(pulling.GetPulling(Student), Is.Null);
            Assert.That(melee.TryGetWeapon(Student, out var weapon, out var component), Is.True);
            Assert.That(melee.AttemptLightAttack(Student, weapon, component!, dummy), Is.True);
        });
        await CheckStep("basic-finish", 12, 12, true);
        await CheckComplete(RMCOnboardingTrack.FullNewbie, room);
    }

    [Test]
    public async Task ServerRefusesDisabledUnknownAndDuplicateRequests()
    {
        var maps = Server.System<SharedMapSystem>();
        var user = ServerSession!;
        MapId[] initial = [];
        async Task Request(RMCOnboardingTrack track)
        {
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                new RMCOnboardingSelectTrackEvent(track, false)));
            await Pair.RunTicksSync(16);
        }

        await Server.WaitPost(() =>
        {
            initial = maps.GetAllMapIds().ToArray();
            Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingEnabled, false);
        });
        await Request(RMCOnboardingTrack.FullNewbie);
        await Client.WaitAssertion(() =>
        {
            var lobby = (LobbyGui)Client.ResolveDependency<IUserInterfaceManager>().ActiveScreen!;
            foreach (var terminal in new[] { false, true })
            {
                Client.CfgMan.SetCVar(CCVars.CMULobbyTerminal, terminal);
                Assert.That(lobby.FindControl<BoxContainer>("DesktopFrame").Visible, Is.EqualTo(terminal));
                Assert.That(lobby.OnboardingButton.VisibleInTree, Is.False);
            }
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(user.AttachedEntity, Is.Null);
            Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingEnabled, true);
        });
        await Request((RMCOnboardingTrack)255);
        await Request((RMCOnboardingTrack)2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(user.AttachedEntity, Is.Null);
            Assert.That(maps.GetAllMapIds(), Is.EquivalentTo(initial));
        });
        await Request(RMCOnboardingTrack.FullNewbie);
        var original = user.AttachedEntity;
        Assert.That(original, Is.Not.Null);
        await Request(RMCOnboardingTrack.Medical);
        await Server.WaitAssertion(() =>
        {
            Assert.That(user.AttachedEntity, Is.EqualTo(original));
            Assert.That(maps.GetAllMapIds().Except(initial).Count(), Is.EqualTo(1));
        });
        await ExitLesson();
        await Pair.RunTicksSync(20);
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new RMCOnboardingActionEvent(0, RMCOnboardingAction.Exit)));
        await Pair.RunTicksSync(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(user.AttachedEntity, Is.Null);
            Assert.That(maps.GetAllMapIds(), Is.EquivalentTo(initial));
        });
    }

    [TestCase("disconnect")]
    [TestCase("ghost")]
    [TestCase("deleted-mob")]
    [TestCase("round-reset")]
    public async Task InterruptedLessonCleansUp(string reason)
    {
        var user = ServerSession!;
        var maps = Server.System<SharedMapSystem>();
        var ticker = Server.System<GameTicker>();
        var mob = EntityUid.Invalid;
        var map = MapId.Nullspace;
        var username = user.Name;
        var net = Client.ResolveDependency<Robust.Shared.Network.IClientNetManager>();
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new RMCOnboardingSelectTrackEvent(RMCOnboardingTrack.FullNewbie, false)));
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            mob = user.AttachedEntity!.Value;
            map = SEntMan.GetComponent<TransformComponent>(mob).MapID;
            Assert.That(maps.MapExists(map), Is.True);
        });

        var panel = TaskPanel;
        switch (reason)
        {
            case "disconnect":
                await Client.WaitPost(() => net.ClientDisconnect("Test lesson disconnect"));
                break;
            case "ghost":
                await Server.WaitAssertion(() =>
                {
                    Assert.That(Server.System<Content.Server.Mind.MindSystem>().TryGetMind(
                        user.UserId, out var mind, out _), Is.True);
                    Assert.That(Server.System<Content.Server.Ghost.GhostSystem>().OnGhostAttempt(
                        mind!.Value, false, viaCommand: true), Is.False);
                });
                break;
            case "deleted-mob":
                await Server.WaitPost(() => SEntMan.QueueDeleteEntity(mob));
                break;
            case "round-reset":
                await Server.WaitPost(() => ticker.RestartRound());
                break;
        }

        await Pair.RunTicksSync(36);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(mob), Is.False, "character leaked");
            Assert.That(maps.MapExists(map), Is.False, "map leaked");
        });
        if (reason == "disconnect")
        {
            Client.SetConnectTarget(Server);
            await Client.WaitPost(() => net.ClientConnect(null!, 0, username));
            await Pair.RunTicksSync(30);
        }

        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(ui.ActiveScreen, Is.InstanceOf<LobbyGui>());
            Assert.That(panel.Parent, Is.Null);
            Client.System<RMCOnboardingSystem>().RequestMenu();
        });
        await Pair.RunTicksSync(18);
        await Client.WaitAssertion(() =>
        {
            var menu = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<RMCOnboardingWindow>().Single();
            menu.Close();
        });
    }

    [TestCase(RMCOnboardingTrack.FullNewbie, "welcome", "medical-welcome")]
    [TestCase(RMCOnboardingTrack.Deployment, "landing-roster", "landing-roster")]
    [TestCase(RMCOnboardingTrack.ZLevels, "z-brief", "z-brief")]
    [TestCase(RMCOnboardingTrack.HiveLife, "hive-birth", "hive-birth")]
    public async Task TwoStudentsUseSeparateRoomsAndRespectServerCapacity(RMCOnboardingTrack course, string first, string otherKey)
    {
        // Borrow an unconnected client with the same content and use the first server's in-memory channel.
        await using var spare = await PoolManager.GetServerClient(new PoolSettings
        {
            // Its connection target changed to another pair's server, so it cannot return to its own pool.
            Connected = false, Dirty = true, Destructive = true,
        });
        await UseOfflineSpeech();
        var second = spare.Client;
        var net = second.ResolveDependency<Robust.Shared.Network.IClientNetManager>();
        var firstUser = ServerSession!;
        var maps = Server.System<SharedMapSystem>();
        var firstRoom = MapId.Nullspace;
        var secondRoom = MapId.Nullspace;
        var initial = Array.Empty<MapId>();
        var oldLimit = Server.CfgMan.GetCVar(RMCCVars.RMCOnboardingMaxSessions);
        var secondMob = EntityUid.Invalid;
        async Task Advance(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await Pair.RunTicksSync(1);
                await second.WaitRunTicks(1);
            }
        }
        var otherCourse = course == RMCOnboardingTrack.FullNewbie ? RMCOnboardingTrack.Medical : course;
        async Task SecondRequest()
        {
            await second.WaitPost(() => second.EntMan.EntityNetManager.SendSystemNetworkMessage(
                new RMCOnboardingSelectTrackEvent(otherCourse, false)));
            await Advance(25);
        }

        static string ReadTask(IUserInterfaceManager ui)
        {
            return PanelFor(ui)
                .FindControl<Label>("TitleLabel").Text ?? "";
        }
        try
        {
            second.SetConnectTarget(Server);
            await second.WaitPost(() => net.ClientConnect(null!, 0, "ares_second"));
            await Advance(35);
            await second.WaitPost(() => second.System<AresLessonProbeSystem>().Audio.Clear());
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(2));
                initial = maps.GetAllMapIds().ToArray();
                Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingMaxSessions, 1);
            });
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                new RMCOnboardingSelectTrackEvent(course, true)));
            await Advance(24);
            await SecondRequest();
            await Server.WaitAssertion(() =>
            {
                var other = Server.PlayerMan.Sessions.Single(x => x.Name == "ares_second");
                Assert.That(other.AttachedEntity, Is.Null, "limit ignored");
                firstRoom = SEntMan.GetComponent<TransformComponent>(firstUser.AttachedEntity!.Value).MapID;
                Assert.That(maps.GetAllMapIds().Except(initial), Is.EquivalentTo(LessonMaps(Student, course)));
                Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingMaxSessions, 2);
            });
            await SecondRequest();
            await Server.WaitAssertion(() =>
            {
                secondMob = Server.PlayerMan.Sessions.Single(x => x.Name == "ares_second").AttachedEntity!.Value;
                secondRoom = SEntMan.GetComponent<TransformComponent>(secondMob).MapID;
                Assert.That(secondRoom, Is.Not.EqualTo(firstRoom));
                Assert.That(maps.GetAllMapIds().Except(initial), Is.EquivalentTo(
                    LessonMaps(Student, course).Concat(LessonMaps(secondMob, otherCourse))));
            });
            await Client.WaitAssertion(() =>
                Assert.That(ReadTask(Client.ResolveDependency<IUserInterfaceManager>()),
                    Is.EqualTo(Robust.Shared.Localization.Loc.GetString($"rmc-onboarding-step-{first}-title"))));
            await second.WaitAssertion(() =>
                Assert.That(ReadTask(second.ResolveDependency<IUserInterfaceManager>()),
                    Is.EqualTo(Robust.Shared.Localization.Loc.GetString($"rmc-onboarding-step-{otherKey}-title"))));
            // Even while both are in-game, a private voice clip and a practice message stay in one room.
            // Include punctuation so automatic sentence completion keeps the expected text unchanged.
            const string line = "Checking private training.";
            if (course == RMCOnboardingTrack.Deployment)
            {
                await Server.WaitAssertion(() =>
                {
                    foreach (var actor in new[] { firstUser.AttachedEntity!.Value, secondMob })
                    {
                        var room = Xform(actor).MapID;
                        var query = SEntMan.EntityQueryEnumerator<Content.Shared.Radio.Components.HeadsetComponent>();
                        var equipped = false;
                        while (query.MoveNext(out var uid, out _))
                        {
                            if (Xform(uid).MapID != room || Id(uid) != "CMUOnboardingHeadset")
                                continue;

                            equipped = Inventory.TryEquip(actor, uid, "ears");
                            break;
                        }
                        Assert.That(equipped, Is.True);
                    }
                });
                await Advance(6);
            }
            var prefix = course switch
            {
                RMCOnboardingTrack.Deployment => ":a ",
                RMCOnboardingTrack.HiveLife => ";",
                _ => "",
            };
            var channel = prefix == "" ? ChatChannel.Local : ChatChannel.Radio;
            await Client.WaitPost(() => Client.ResolveDependency<IChatManager>().SendMessage(prefix + line, ChatSelectChannel.Local));
            await Advance(20);
            string[] Messages(IUserInterfaceManager manager) => manager.GetUIController<ChatUIController>()
                .History.Where(entry => entry.Msg.Channel == channel).Select(entry => entry.Msg.Message).ToArray();
            await Client.WaitAssertion(() =>
            {
                Assert.That(Probe.Audio, Has.Count.EqualTo(1));
                Assert.That(Messages(Ui), Does.Contain(line));
            });
            await second.WaitAssertion(() =>
            {
                Assert.That(second.System<AresLessonProbeSystem>().Audio, Is.Empty);
                Assert.That(Messages(second.ResolveDependency<IUserInterfaceManager>()), Does.Not.Contain(line));
            });
            await ExitLesson();
            await Advance(24);
            await Server.WaitAssertion(() =>
            {
                Assert.That(maps.MapExists(firstRoom), Is.False);
                Assert.That(maps.MapExists(secondRoom), Is.True);
                Assert.That(maps.GetAllMapIds().Except(initial), Is.EquivalentTo(LessonMaps(secondMob, otherCourse)));
                Assert.That(SEntMan.EntityExists(secondMob), Is.True);
                Assert.That(Server.PlayerMan.Sessions.Single(x => x.Name == "ares_second").AttachedEntity, Is.EqualTo(secondMob));
            });
            await second.WaitAssertion(() =>
                Assert.That(ReadTask(second.ResolveDependency<IUserInterfaceManager>()),
                    Is.EqualTo(Robust.Shared.Localization.Loc.GetString($"rmc-onboarding-step-{otherKey}-title"))));
            var otherPanel = PanelFor(second.ResolveDependency<IUserInterfaceManager>());
            await SendClick(second, otherPanel.FindControl<Button>("ExitButton"));
            await Advance(24);
            await Server.WaitAssertion(() => Assert.That(maps.GetAllMapIds(), Is.EquivalentTo(initial)));
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(RMCCVars.RMCOnboardingMaxSessions, oldLimit));
            await second.WaitPost(() => net.ClientDisconnect("Second student finished"));
            await Advance(16);
        }
        await spare.CleanReturnAsync();
    }

    [TestCase(RMCOnboardingTrack.FullNewbie, false)]
    [TestCase(RMCOnboardingTrack.MilitaryEquipment, false)]
    [TestCase(RMCOnboardingTrack.Medical, false)]
    [TestCase(RMCOnboardingTrack.Requisitions, false)]
    [TestCase(RMCOnboardingTrack.Corpsman, false)]
    [TestCase(RMCOnboardingTrack.Drone, false)]
    [TestCase(RMCOnboardingTrack.Predalien, false)]
    [TestCase(RMCOnboardingTrack.Deployment, false)]
    [TestCase(RMCOnboardingTrack.Tactics, false)]
    [TestCase(RMCOnboardingTrack.ZLevels, true)]
    [TestCase(RMCOnboardingTrack.Engineering, true)]
    [TestCase(RMCOnboardingTrack.HiveLife, true)]
    [TestCase(RMCOnboardingTrack.CombatCastes, false)]
    [TestCase(RMCOnboardingTrack.FullNewbie, true)]
    public async Task MenuCourseAndExit(RMCOnboardingTrack track, bool terminal)
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var maps = Server.System<SharedMapSystem>();
        var ticker = Server.System<GameTicker>();
        var session = ServerSession!;
        MapId[] initial = [];
        await Server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.Null);
            initial = maps.GetAllMapIds().ToArray();
        });
        var lobby = (LobbyGui)ui.ActiveScreen!;
        await Client.WaitAssertion(() =>
        {
            Client.CfgMan.SetCVar(CCVars.CMULobbyTerminal, terminal);
            Assert.That(lobby.FindControl<BoxContainer>("DesktopFrame").Visible, Is.EqualTo(terminal));
            Assert.That(lobby.OnboardingButton.VisibleInTree, Is.True, "button hidden in selected layout");
        });
        await Click(lobby.OnboardingButton);
        var menu = ui.WindowRoot.Children.OfType<RMCOnboardingWindow>().Single();
        await SelectCategory(menu, track);
        var buttons = menu.FindControl<BoxContainer>("TrackList").Children
            .Select(c => c.Children.OfType<Button>().Single()).ToArray();
        Assert.That(buttons.Length, Is.EqualTo(RMCOnboardingTracks.Default.Length));
        Assert.That(buttons.All(x => !x.Disabled), Is.True);
        await Click(buttons[Array.IndexOf(RMCOnboardingTracks.Default, track)]);
        await Pair.RunTicksSync(16);
        MapId map = MapId.Nullspace;
        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.Not.Null, "training character");
            mob = session.AttachedEntity!.Value;
            map = SEntMan.GetComponent<TransformComponent>(mob).MapID;
            Assert.That(map, Is.Not.EqualTo(MapId.Nullspace));
            Assert.That(initial, Does.Not.Contain(map));
            Assert.That(maps.GetAllMapIds().Except(initial).ToArray(), Is.EquivalentTo(LessonMaps(mob, track)));
        });
        var panel = PanelFor(ui);
        Assert.That(panel.FindControl<Label>("TitleLabel").Text, Is.Not.Empty);
        await Click(panel.FindControl<Button>("ExitButton"));
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.Null, "should detach student");
            Assert.That(SEntMan.EntityExists(mob), Is.False, "character leaked");
            Assert.That(maps.MapExists(map), Is.False, "map leaked");
            Assert.That(maps.GetAllMapIds(), Is.EquivalentTo(initial));
            Assert.That(ticker.PlayerGameStatuses[session.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(ui.ActiveScreen, Is.InstanceOf<LobbyGui>());
            Assert.That(panel.Parent, Is.Null);
        });
    }
}
