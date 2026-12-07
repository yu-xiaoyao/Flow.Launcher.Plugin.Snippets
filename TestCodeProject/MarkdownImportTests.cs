using System;
using System.IO;
using Flow.Launcher.Plugin.Snippets;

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
            File.WriteAllText(Path.Combine(root, "nested", "ONE.md"), "duplicate");

            var result = MarkdownImportService.Read(root);
            var one = result.Items.Find(item => item.Name.Equals("one", StringComparison.OrdinalIgnoreCase));
            var two = result.Items.Find(item => item.Name == "two");
            if (result.Items.Count != 2 || one == null || two == null || one.Value != "body\n---\nkept")
                return Fail("recursive import, duplicate handling, or frontmatter parsing");

            var single = MarkdownImportService.Read(Path.Combine(root, "one.md"));
            if (single.Items.Count != 1 || single.Items[0].Name != "one")
                return Fail("single file import");

            File.WriteAllText(Path.Combine(root, "bad.md"), "---\nunclosed: true");
            var bad = MarkdownImportService.Read(Path.Combine(root, "bad.md"));
            if (bad.Issues.Count != 1 || bad.Items.Count != 0)
                return Fail("malformed frontmatter reporting");

            var invalid = Path.Combine(root, "invalid.md");
            File.WriteAllBytes(invalid, new byte[] { 0xFF, 0xFE, 0xFD });
            var invalidResult = MarkdownImportService.Read(invalid);
            if (invalidResult.Issues.Count != 1 || invalidResult.Items.Count != 0)
                return Fail("invalid UTF-8 reporting");

            Console.WriteLine("Markdown import tests passed");
            return true;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static bool Fail(string message)
    {
        Console.WriteLine($"Markdown import test failed: {message}");
        return false;
    }
}
