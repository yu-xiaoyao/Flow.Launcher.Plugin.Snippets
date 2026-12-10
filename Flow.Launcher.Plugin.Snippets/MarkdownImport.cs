using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Flow.Launcher.Plugin.Snippets;

public sealed class MarkdownImportItem
{
    public string Name { get; init; }
    public string Value { get; init; }
    public string SourcePath { get; init; }
}

public sealed class MarkdownImportIssue
{
    public string SourcePath { get; init; }
    public string Reason { get; init; }
}

public sealed class MarkdownImportReadResult
{
    public List<MarkdownImportItem> Items { get; } = new();
    public List<MarkdownImportIssue> Issues { get; } = new();
    public int EmptyCount { get; set; }
    public int DuplicateCount { get; set; }
}

public sealed class MarkdownImportWriteResult
{
    public int ImportedCount { get; init; }
    public int SkippedCount { get; init; }
}

public static class MarkdownImportService
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    public static MarkdownImportReadResult Read(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            throw new ArgumentException("A Markdown file or directory is required.", nameof(sourcePath));

        var path = Path.GetFullPath(sourcePath);
        if (File.Exists(path))
        {
            if (!string.Equals(Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The selected file must have a .md extension.", nameof(sourcePath));
            return ReadFiles(new[] { path });
        }

        if (Directory.Exists(path))
        {
            var paths = new List<string>();
            var traversalIssues = new List<MarkdownImportIssue>();
            var pending = new Stack<string>();
            pending.Push(path);
            while (pending.Count > 0)
            {
                var directory = pending.Pop();
                try
                {
                    paths.AddRange(Directory.EnumerateFiles(directory)
                        .Where(file => string.Equals(Path.GetExtension(file), ".md", StringComparison.OrdinalIgnoreCase)));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    traversalIssues.Add(new MarkdownImportIssue { SourcePath = directory, Reason = error.Message });
                }

                try
                {
                    foreach (var child in Directory.EnumerateDirectories(directory))
                    {
                        try
                        {
                            if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                                pending.Push(child);
                        }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                        {
                            traversalIssues.Add(new MarkdownImportIssue { SourcePath = child, Reason = error.Message });
                        }
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    traversalIssues.Add(new MarkdownImportIssue { SourcePath = directory, Reason = error.Message });
                }
            }

            var result = ReadFiles(paths);
            result.Issues.InsertRange(0, traversalIssues);
            return result;
        }

        throw new FileNotFoundException("The selected Markdown file or directory does not exist.", path);
    }

    internal static MarkdownImportReadResult ReadFiles(IEnumerable<string> paths)
    {
        var result = new MarkdownImportReadResult();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths.OrderBy(item => item, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var markdown = StrictUtf8.GetString(File.ReadAllBytes(path));
                var body = StripFrontmatter(markdown);
                if (string.IsNullOrWhiteSpace(body))
                {
                    result.EmptyCount++;
                    continue;
                }

                var name = Path.GetFileNameWithoutExtension(path);
                if (!names.Add(name))
                {
                    result.DuplicateCount++;
                    continue;
                }

                result.Items.Add(new MarkdownImportItem
                {
                    Name = name,
                    Value = body,
                    SourcePath = path,
                });
            }
            catch (MalformedFrontmatterException error)
            {
                result.Issues.Add(new MarkdownImportIssue { SourcePath = path, Reason = error.Message });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                result.Issues.Add(new MarkdownImportIssue { SourcePath = path, Reason = error.Message });
            }
        }

        return result;
    }

    internal static string StripFrontmatter(string markdown)
    {
        var text = markdown.TrimStart('\ufeff');
        using var reader = new StringReader(text);
        var first = reader.ReadLine();
        if (!string.Equals(first?.Trim(), "---", StringComparison.Ordinal))
            return text.Trim();

        string line;
        while ((line = reader.ReadLine()) != null)
        {
            if (line.Trim() is "---" or "...")
            {
                var body = new List<string>();
                while ((line = reader.ReadLine()) != null)
                    body.Add(line);
                return string.Join(Environment.NewLine, body).Trim();
            }
        }

        throw new MalformedFrontmatterException("YAML frontmatter is not closed.");
    }

    private sealed class MalformedFrontmatterException : Exception
    {
        public MalformedFrontmatterException(string message) : base(message) { }
    }
}
