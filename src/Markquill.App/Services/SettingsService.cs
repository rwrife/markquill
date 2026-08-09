using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Markquill.App.Models;

namespace Markquill.App.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters =
        {
            new JsonStringEnumConverter()
        }
    };

    private readonly string _settingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "markquill");

    private readonly string _settingsPath;

    public SettingsService()
    {
        _settingsPath = Path.Combine(_settingsDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(_settingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

            if (settings is null)
            {
                return new AppSettings();
            }

            settings.RecentFiles ??= new List<string>();
            settings.LocalAi ??= new LocalAiSettings();

            if (string.IsNullOrWhiteSpace(settings.LocalAi.EndpointUrl))
            {
                settings.LocalAi.EndpointUrl = "http://localhost:11434";
            }

            if (string.IsNullOrWhiteSpace(settings.LocalAi.ModelName))
            {
                settings.LocalAi.ModelName = "qwen2.5:0.5b";
            }

            settings.LocalAi.RequestTimeoutSeconds = Math.Clamp(settings.LocalAi.RequestTimeoutSeconds, 2, 30);

            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(_settingsDirectory);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(_settingsPath, json);
    }
}
