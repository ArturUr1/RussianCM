using Content.IntegrationTests.Fixtures;
using Content.Server._RMC14.Chat.Chat;
using Robust.Shared.Localization; // RuMC edit

namespace Content.IntegrationTests.CMU14.Chat;

public sealed class CMUChatSanitizeTest : GameTest
{
    [Test]
    public async Task XenoVocabularyOnlyReplacesXenoSpeech()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var chat = Server.System<CMChatSystem>();
            var marine = SEntMan.SpawnAttachedTo("CMMobHuman", map.GridCoords);
            var xeno = SEntMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            const string message = "Sniper, synth, medic, m34, m54, radio, carp, parasites, hiveys";
            Assert.That(chat.SanitizeMessageReplaceWords(marine, message), Is.EqualTo(message));
            Assert.That(chat.SanitizeMessageReplaceWords(xeno, message), Is.EqualTo(
                "Long spitter, fake host, tall healer, fire spitter, fire spitter, talk box, aquatic creature, children, hivelords"));
        });
    }

    [Test]
    public async Task AdminReferencesSurviveFactionReplacements()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var chat = Server.System<CMChatSystem>();
            var marine = SEntMan.SpawnAttachedTo("CMMobHuman", map.GridCoords);
            var xeno = SEntMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            // RuMC edit start: words from the current locale
            var message = $"Admins, admin, admins, {Loc.GetString("cm-chatsan-word-eorg-marine")}";
            Assert.That(chat.SanitizeMessageReplaceWords(marine, message), Is.EqualTo($"Admins, admin, admins, {Loc.GetString("cm-chatsan-replacement-eorg-marine")}"));
            Assert.That(chat.SanitizeMessageReplaceWords(xeno, message), Is.EqualTo($"Admins, admin, admins, {Loc.GetString("cm-chatsan-replacement-eorg-xeno")}"));
            // RuMC edit end
        });
    }
}
