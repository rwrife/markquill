using System.IO;
using System.Text.Json;
using Markquill.App.Models;

namespace Markquill.App.Services;

public sealed class SnippetService
{
    private readonly string _settingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "markquill");

    private readonly string _snippetPath;

    public SnippetService()
    {
        _snippetPath = Path.Combine(_settingsDirectory, "snippets.json");
    }

    public IReadOnlyList<SnippetDefinition> GetBuiltInSnippets()
    {
        return BuiltIns
            .Select(Clone)
            .ToList();
    }

    public IReadOnlyList<SnippetDefinition> LoadAllSnippets()
    {
        var merged = GetBuiltInSnippets().ToDictionary(
            snippet => snippet.Name,
            snippet => snippet,
            StringComparer.OrdinalIgnoreCase);

        foreach (var custom in LoadCustomSnippets())
        {
            merged[custom.Name] = custom;
        }

        return merged.Values
            .OrderBy(snippet => snippet.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<SnippetDefinition> LoadCustomSnippets()
    {
        try
        {
            if (!File.Exists(_snippetPath))
            {
                return new List<SnippetDefinition>();
            }

            var json = File.ReadAllText(_snippetPath);
            var snippets = JsonSerializer.Deserialize<List<SnippetDefinition>>(json) ?? new List<SnippetDefinition>();

            return snippets
                .Where(snippet => !string.IsNullOrWhiteSpace(snippet.Name))
                .Select(snippet =>
                {
                    snippet.Name = snippet.Name.Trim();
                    snippet.Content ??= string.Empty;
                    snippet.IsBuiltIn = false;
                    return snippet;
                })
                .ToList();
        }
        catch
        {
            return new List<SnippetDefinition>();
        }
    }

    public void SaveCustomSnippets(IEnumerable<SnippetDefinition> snippets)
    {
        var cleaned = snippets
            .Where(snippet => !string.IsNullOrWhiteSpace(snippet.Name))
            .Select(snippet => new SnippetDefinition
            {
                Name = snippet.Name.Trim(),
                Content = snippet.Content ?? string.Empty,
                IsBuiltIn = false
            })
            .GroupBy(snippet => snippet.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Last())
            .OrderBy(snippet => snippet.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Directory.CreateDirectory(_settingsDirectory);

        var json = JsonSerializer.Serialize(cleaned, new JsonSerializerOptions
        {
            WriteIndented = true
        });

        File.WriteAllText(_snippetPath, json);
    }

    private static SnippetDefinition Clone(SnippetDefinition snippet)
    {
        return new SnippetDefinition
        {
            Name = snippet.Name,
            Content = snippet.Content,
            IsBuiltIn = snippet.IsBuiltIn
        };
    }

    private static readonly IReadOnlyList<SnippetDefinition> BuiltIns =
        new List<SnippetDefinition>
        {
            new()
            {
                Name = "table",
                Content = """
                          | Column | Value |
                          | --- | --- |
                          | $0 | |
                          """,
                IsBuiltIn = true
            },
            new()
            {
                Name = "frontmatter",
                Content = """
                          ---
                          title: 
                          date: 
                          tags: []
                          ---

                          $0
                          """,
                IsBuiltIn = true
            },
            new()
            {
                Name = "callout",
                Content = """
                          > [!NOTE]
                          > $0
                          """,
                IsBuiltIn = true
            },
            new()
            {
                Name = "code",
                Content = """
                          ```text
                          $0
                          ```
                          """,
                IsBuiltIn = true
            }
        };
}
