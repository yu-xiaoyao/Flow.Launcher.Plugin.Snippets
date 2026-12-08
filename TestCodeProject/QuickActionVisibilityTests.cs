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
            Check(!new Settings().AlwaysShowQuickActions, "default off");
            Check(!JsonSerializer.Deserialize<Settings>("{}").AlwaysShowQuickActions, "legacy settings remain off");
            var persisted = JsonSerializer.Deserialize<Settings>(
                JsonSerializer.Serialize(new Settings { AlwaysShowQuickActions = true }));
            Check(persisted.AlwaysShowQuickActions, "enabled setting round-trip");

            foreach (var mode in Enum.GetValues<SearchFolderMode>())
            {
                var store = new FakeSnippetManage();
                var harness = new SnippetsHarness(store, new Settings { SearchFolderMode = mode });
                Check(harness.Query("sp").SequenceEqual(QuickActions), "empty library, disabled");
                harness.Settings.AlwaysShowQuickActions = true;
                Check(harness.Query("sp").SequenceEqual(QuickActions), "empty library, enabled, no duplicate");

                store.AddSnippet("alpha", value: "first");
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

                harness.Settings.AlwaysShowQuickActions = false;
                Check(harness.Query("sp").SequenceEqual(recent), "turning off restores original behavior");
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
