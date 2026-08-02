namespace Markquill.App.Models;

public sealed class LocalAiSettings
{
    public LocalAiEndpointType EndpointType { get; set; } = LocalAiEndpointType.Ollama;

    public string EndpointUrl { get; set; } = "http://localhost:11434";

    public string ModelName { get; set; } = "qwen2.5:0.5b";

    public int RequestTimeoutSeconds { get; set; } = 8;
}
