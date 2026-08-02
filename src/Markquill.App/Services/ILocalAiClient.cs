using Markquill.App.Models;

namespace Markquill.App.Services;

public interface ILocalAiClient
{
    Task<LocalAiProbeResult> ProbeAsync(LocalAiSettings settings, CancellationToken cancellationToken = default);

    Task<string> GenerateAsync(LocalAiSettings settings, string prompt, CancellationToken cancellationToken = default);
}
