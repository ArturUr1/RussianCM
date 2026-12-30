using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Discord;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.CMU14.Guidebook;

[TestFixture]
public sealed class CMURulesGuidebookTest : GameTest
{
    private static readonly ProtoId<GuideEntryPrototype> Overview = "RMCOverview";

    [Test]
    public async Task NumberedRulesMatchTheGuidebookTree()
    {
        await Client.WaitAssertion(() =>
        {
            var parser = Client.ResolveDependency<DocumentParsingManager>();
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var visited = new HashSet<string>();
            var numbered = CProtoMan.EnumeratePrototypes<GuideEntryPrototype>()
                .Select(entry => entry.Id).Where(IsNumbered).ToArray();

            Assert.That(numbered, Is.Not.Empty);
            Visit(Overview);
            Assert.That(visited, Is.EquivalentTo(numbered.Append(Overview.Id)));

            void Visit(ProtoId<GuideEntryPrototype> id)
            {
                var entry = CProtoMan.Index(id);
                Assert.That(visited.Add(entry.Id), Is.True, entry.Id);
                Assert.That(entry.IsCM, Is.True, entry.Id);
                if (entry.Id != Overview.Id)
                    Assert.That(entry.RuleEntry, Is.False, entry.Id);
                Assert.That(loc.TryGetString(entry.Name, out _), Is.True, entry.Name);

                using var document = new Document();
                Assert.That(parser.TryAddMarkup(document, id), Is.True, entry.Id);
                var controls = Descendants(document).ToArray();
                Assert.That(controls.OfType<GuidebookError>(), Is.Empty, entry.Id);
                var labels = controls.OfType<RichTextLabel>().ToArray();
                Assert.That(labels, Is.Not.Empty, entry.Id);

                var links = labels.SelectMany(label => label.Nodes)
                    .Where(node => node.Name == "textlink" && !node.Closing)
                    .Select(node => node.Attributes["link"].StringValue).ToArray();
                foreach (var link in links)
                    Assert.That(CProtoMan.HasIndex<GuideEntryPrototype>(link), Is.True, $"{entry.Id} -> {link}");

                // Leaf pages can refer to rules in other chapters without owning them.
                if (entry.Children.Count == 0)
                    return;

                Assert.That(links, Is.EqualTo(entry.Children.Select(child => child.Id)), entry.Id);
                foreach (var child in entry.Children.Where(child => IsNumbered(child.Id)))
                    Visit(child);
            }
        });
    }

    private static readonly string[] RetiredRuleDocuments =
    {
        "/ServerInfo/Guidebook/CMU14/Rules/AU14GeneralRules.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/AU14HighRoleplayRoles.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/AU14RoleplayRules.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/AU14ZeroTolerance.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/Gamemodes/AU14GamemodeRulesColonyFall.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/Gamemodes/AU14GamemodeRulesDistressSignal.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/Gamemodes/AU14GamemodeRulesForceOnForce.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/Gamemodes/AU14GamemodeRulesInsurgency.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/Gamemodes/AU14GamemodeRulesOverview.xml",
        "/ServerInfo/Guidebook/CMU14/Rules/Gamemodes/AU14GamemodeRulesPrometheus.xml",
        "/ServerInfo/Guidebook/_RMC14/Rules/AU14.xml",
    };

    [Test]
    public async Task UpstreamRuleDocumentsRemainUnregistered()
    {
        await Client.WaitAssertion(() => Check(Client.ResolveDependency<IResourceManager>(), CProtoMan));
        await Server.WaitAssertion(() => Check(Server.ResolveDependency<IResourceManager>(), SProtoMan));

        static void Check(IResourceManager resources, IPrototypeManager prototypes)
        {
            var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>().ToArray();
            foreach (var path in RetiredRuleDocuments)
            {
                Assert.That(resources.ContentFileExists(new ResPath(path)), Is.True, path);
                Assert.That(entries.Select(entry => entry.Text.ToString()), Does.Not.Contain(path), path);
            }

            Assert.That(entries.Select(entry => entry.Id).Where(IsRetiredRule), Is.Empty);
        }
    }

    [Test]
    public async Task DiscordCatalogsExcludeRetiredRules()
    {
        await Server.WaitAssertion(() =>
        {
            var publisher = SEntMan.System<CMUDiscordDocumentationSystem>();
            var rules = publisher.CollectRules();
            var guides = publisher.CollectGuides();
            var active = rules.Select(entry => entry.Id).ToArray();

            Assert.That(active, Does.Contain(Overview.Id));
            Assert.That(active, Does.Contain("RuMCRule25"));
            Assert.That(active, Does.Contain("AU14YautjaHonorCode"));
            Assert.That(active, Does.Contain("AU14YautjaHonorCodePrey"));
            Assert.That(active.Where(IsNumbered),
                Is.EquivalentTo(SProtoMan.EnumeratePrototypes<GuideEntryPrototype>()
                    .Select(entry => entry.Id).Where(IsNumbered)));
            Assert.That(guides.Select(entry => entry.Id), Does.Contain("CMUGuidebook"));

            var published = rules.Concat(guides).ToArray();
            Assert.That(published.Select(entry => entry.Id).Where(IsRetiredRule), Is.Empty);
            foreach (var path in RetiredRuleDocuments)
                Assert.That(published.Select(entry => entry.Text.ToString()), Does.Not.Contain(path), path);
        });
    }

    private static bool IsRetiredRule(string id) => id.StartsWith("AU14Rules", StringComparison.Ordinal)
        || id.StartsWith("AU14GamemodeRules", StringComparison.Ordinal)
        || id == "AU14HighRoleplayRoles";

    private static bool IsNumbered(string id) => id.StartsWith("RuMCRule", StringComparison.Ordinal);

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
