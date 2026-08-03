namespace Markquill.App.Models;

public sealed class AppSettings
{
    public List<string> RecentFiles { get; set; } = new();

    public LocalAiSettings LocalAi { get; set; } = new();
}
