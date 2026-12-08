using System.Text.Json;
using Flow.Launcher.Plugin.Snippets;

namespace TestCodeProject;

internal static class QuickActionVisibilityTests
{
    private static readonly string[] QuickActions = { "snippets_plugin_manage_snippets", "snippets_plugin_add" };

    internal static bool Run()
    {
        try
        {
            Check(!new Settings().AlwaysShowQuickActions && !new Settings().QuickActionsAtEnd, "defaults off");
            var legacy = JsonSerializer.Deserialize<Settings>("{}");
            Check(!legacy.AlwaysShowQuickActions && !legacy.QuickActionsAtEnd, "legacy settings remain off");
            var persisted = JsonSerializer.Deserialize<Settings>(
                JsonSerializer.Serialize(new Settings { AlwaysShowQuickActions = true, QuickActionsAtEnd = true }));
            Check(persisted.AlwaysShowQuickActions && persisted.QuickActionsAtEnd, "enabled settings round-trip");

            foreach (var mode in Enum.GetValues<SearchFolderMode>())
            {
                var store = new FakeSnippetManage();
                var harness = new SnippetsHarness(store, new Settings { SearchFolderMode = mode });
                foreach (var always in new[] { false, true })
                {
                    harness.Settings.AlwaysShowQuickActions = always;
                    foreach (var bottom in new[] { false, true })
                    {
                        harness.Settings.QuickActionsAtEnd = bottom;
                        Check(harness.Query("sp").SequenceEqual(QuickActions), "empty library, no duplicate");
                        Check(harness.Query("sp add").SequenceEqual(new[] { QuickActions[1] }), "empty library add alias");
                        Check(harness.Query("sp MANAGE").SequenceEqual(new[] { QuickActions[0] }), "empty library manage alias");
                    }
                }
                harness.Settings.QuickActionsAtEnd = false;

                store.AddSnippet("alpha", value: "first");
                store.Snippets.Single(s => s.Name == "alpha").Faviorites = 1;
                store.AddSnippet("beta", value: "second");
                harness.Settings.AlwaysShowQuickActions = false;
                var recent = harness.Query("sp");
                Check(recent.Count == 2 && recent.Contains("alpha") && recent.Contains("beta"),
                    "populated library, disabled");
                var search = harness.Query("sp alpha");
                var suggestion = harness.Query("sp new value");
                var folderSearch = harness.Query("sp :f");

                harness.Settings.AlwaysShowQuickActions = true;
                var enabled = harness.QueryFull("sp");
                Check(enabled.Select(r => r.Title).SequenceEqual(QuickActions.Concat(recent)),
                    "both actions precede recent snippets");
                Check(enabled.Take(2).All(r => r.Action != null), "quick actions remain executable");
                Check(harness.Query("sp alpha").SequenceEqual(search), "matching search unchanged");
                Check(harness.Query("sp new value").SequenceEqual(suggestion), "creation suggestions unchanged");
                Check(harness.Query("sp :f").SequenceEqual(folderSearch), "folder query unchanged");

                Check(enabled.Take(2).All(r => !r.AddSelectedCount && r.Score > 0),
                    "top quick actions have explicit host priority");
                Check(enabled[0].AutoCompleteText == "sp manage" && enabled[1].AutoCompleteText == "sp add",
                    "quick action autocomplete aliases");

                harness.Settings.QuickActionsAtEnd = true;
                var atEnd = harness.QueryFull("sp");
                Check(atEnd.Select(r => r.Title).SequenceEqual(new[] { "alpha", "beta" }.Concat(QuickActions)),
                    "favorites first, actions last");
                Check(atEnd[0].Score > atEnd[1].Score && atEnd[1].Score > atEnd[2].Score &&
                    atEnd.All(r => !r.AddSelectedCount), "host ranking respects favorites and bottom placement");
                Check(harness.Query("sp alpha").SequenceEqual(search), "bottom placement leaves search unchanged");

                foreach (var always in new[] { false, true })
                {
                    harness.Settings.AlwaysShowQuickActions = always;
                    foreach (var bottom in new[] { false, true })
                    {
                        harness.Settings.QuickActionsAtEnd = bottom;
                        Check(harness.Query("sp add").SequenceEqual(always ? new[] { QuickActions[1] } : Array.Empty<string>()),
                            "populated library add follows visibility");
                        Check(harness.Query("sp MANAGE").SequenceEqual(always ? new[] { QuickActions[0] } : Array.Empty<string>()),
                            "populated library manage follows visibility, case-insensitive");
                    }
                }

                harness.Settings.AlwaysShowQuickActions = false;
                Check(harness.Query("sp").SequenceEqual(recent), "turning off restores original behavior");
                store.AddSnippet("add");
                store.AddSnippet("manage");
                foreach (var always in new[] { false, true })
                {
                    harness.Settings.AlwaysShowQuickActions = always;
                    foreach (var bottom in new[] { false, true })
                    {
                        harness.Settings.QuickActionsAtEnd = bottom;
                        Check(harness.Query("sp add").SequenceEqual(always ? new[] { QuickActions[1], "add" } : new[] { "add" }),
                            "add name collision preserves matching snippet");
                        Check(harness.Query("sp manage").SequenceEqual(always ? new[] { QuickActions[0], "manage" } : new[] { "manage" }),
                            "manage name collision preserves matching snippet");
                    }
                }
                harness.Settings.AlwaysShowQuickActions = false;
                store.Snippets.Clear();
                Check(harness.Query("sp").SequenceEqual(QuickActions), "actions return after last snippet removed");
                Check(harness.Query("sp add").SequenceEqual(new[] { QuickActions[1] }), "add returns after last snippet removed");
                Check(harness.Query("sp manage").SequenceEqual(new[] { QuickActions[0] }), "manage returns after last snippet removed");
            }

            Console.WriteLine("Quick action visibility regressions passed.");
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return false;
        }
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("Quick action visibility: " + name);
    }
}
