using System;
using System.IO;
using Flow.Launcher.Plugin.Snippets;
using Flow.Launcher.Plugin.Snippets.Sqlite;
using Microsoft.Data.Sqlite;

namespace TestCodeProject;

internal static class MarkdownImportTests
{
    public static bool Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "flow-snippets-md-" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(root, "nested"));
        try
        {
            File.WriteAllText(Path.Combine(root, "one.md"), "---\ntitle: ignored\n---\nbody\n---\nkept");
            File.WriteAllText(Path.Combine(root, "nested", "two.md"), "two body");
            File.WriteAllText(Path.Combine(root, "nested", "ignore.txt"), "not markdown");

            var result = MarkdownImportService.Read(root);
            var one = result.Items.Find(item => item.Name.Equals("one", StringComparison.OrdinalIgnoreCase));
            var two = result.Items.Find(item => item.Name == "two");
            var expectedBody = string.Join(Environment.NewLine, "body", "---", "kept");
            if (result.Items.Count != 2 || one == null || two == null || one.Value != expectedBody)
                return Fail($"recursive import, duplicate handling, or frontmatter parsing (count={result.Items.Count}, one={one?.Value?.Replace(Environment.NewLine, "<NL>") ?? "<missing>"}, two={two?.Value ?? "<missing>"})");

            File.WriteAllText(Path.Combine(root, "duplicate.md"), "first");
            File.WriteAllText(Path.Combine(root, "nested", "DUPLICATE.md"), "second");
            var duplicates = MarkdownImportService.Read(root);
            if (duplicates.Items.FindAll(item => item.Name.Equals("duplicate", StringComparison.OrdinalIgnoreCase)).Count != 1)
                return Fail("case-insensitive duplicate handling");

            var single = MarkdownImportService.Read(Path.Combine(root, "one.md"));
            if (single.Items.Count != 1 || single.Items[0].Name != "one")
                return Fail("single file import");

            File.WriteAllText(Path.Combine(root, "bad.md"), "---\nunclosed: true");
            var bad = MarkdownImportService.Read(Path.Combine(root, "bad.md"));
            if (bad.Issues.Count != 1 || bad.Items.Count != 0)
                return Fail("malformed frontmatter reporting");

            var invalid = Path.Combine(root, "invalid.md");
            File.WriteAllBytes(invalid, new byte[] { 0xC3, 0x28 });
            var invalidResult = MarkdownImportService.Read(invalid);
            if (invalidResult.Issues.Count != 1 || invalidResult.Items.Count != 0)
                return Fail("invalid UTF-8 reporting");

            var databaseDirectory = Path.Combine(root, "database");
            Directory.CreateDirectory(databaseDirectory);
            var manage = new MsSqliteSnippetManage(databaseDirectory, null, true);
            manage.Init(false);
            var unfiledItem = new MarkdownImportItem { Name = "unfiled", Value = "single file" };
            MarkdownImportWriteResult unfiledWrite;
            try
            {
                unfiledWrite = manage.ImportMarkdown(new[] { unfiledItem }, null);
            }
            catch (ArgumentException error)
            {
                return Fail($"single Markdown import without a destination folder: {error.Message}");
            }
            if (unfiledWrite.ImportedCount != 1 || !manage.ListNoFolder().Exists(item => item.Name == "unfiled"))
                return Fail("single Markdown import without a destination folder");

            var duplicateUnfiledWrite = manage.ImportMarkdown(new[] { unfiledItem }, null);
            if (duplicateUnfiledWrite.ImportedCount != 0 || duplicateUnfiledWrite.SkippedCount != 1)
                return Fail("duplicate handling for unfiled snippets");

            var directoryItem = new MarkdownImportItem { Name = "directory-prompt", Value = "directory import" };
            var directoryWrite = manage.ImportMarkdown(new[] { directoryItem }, "prompt-directory");
            if (directoryWrite.ImportedCount != 1 || manage.List(folderName: "prompt-directory").Find(item => item.Name == "directory-prompt") == null)
                return Fail("directory Markdown import into a named folder");

            var manualDestinationItem = new MarkdownImportItem { Name = "manual-destination", Value = "selected folder" };
            manage.AddFolder("existing-folder");
            var manualDestinationWrite = manage.ImportMarkdown(new[] { manualDestinationItem }, "existing-folder");
            if (manualDestinationWrite.ImportedCount != 1 || manage.List(folderName: "existing-folder").Find(item => item.Name == "manual-destination") == null)
                return Fail("Markdown import into a selected existing folder");

            var duplicateAcrossFolderWrite = manage.ImportMarkdown(new[] { unfiledItem }, "prompt-directory");
            if (duplicateAcrossFolderWrite.ImportedCount != 1 || manage.List(folderName: "prompt-directory").Find(item => item.Name == "unfiled") == null)
                return Fail("duplicate names remain independent across destination folders");

            Console.WriteLine("Markdown import tests passed");
            return true;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(root, recursive: true);
        }
    }

    private static bool Fail(string message)
    {
        Console.WriteLine($"Markdown import test failed: {message}");
        return false;
    }
}
