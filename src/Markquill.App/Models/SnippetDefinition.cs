using System.Text.Json.Serialization;

namespace Markquill.App.Models;

public sealed class SnippetDefinition
{
    public string Name { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsBuiltIn { get; set; }
}
