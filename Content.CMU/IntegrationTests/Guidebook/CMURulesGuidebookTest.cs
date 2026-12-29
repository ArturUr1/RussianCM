using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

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
