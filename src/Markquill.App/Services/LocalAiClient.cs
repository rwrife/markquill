using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Markquill.App.Models;

namespace Markquill.App.Services;

public sealed class LocalAiClient : ILocalAiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;

    public LocalAiClient()
        : this(new HttpClient())
    {
    }

    public LocalAiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<LocalAiProbeResult> ProbeAsync(LocalAiSettings settings, CancellationToken cancellationToken = default)
    {
        try
        {
            var timeoutSeconds = Math.Clamp(settings.RequestTimeoutSeconds, 2, 30);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            return settings.EndpointType switch
            {
                LocalAiEndpointType.Ollama => await ProbeOllamaAsync(settings, timeoutCts.Token),
                LocalAiEndpointType.OpenAiCompatible => await ProbeOpenAiCompatibleAsync(settings, timeoutCts.Token),
                _ => LocalAiProbeResult.Failure("Unsupported endpoint type.")
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return LocalAiProbeResult.Failure("Connection timed out.");
        }
        catch (Exception ex)
        {
            return LocalAiProbeResult.Failure(ex.Message);
        }
    }

    public async Task<string> GenerateAsync(LocalAiSettings settings, string prompt, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            throw new ArgumentException("Prompt cannot be empty.", nameof(prompt));
        }

        var baseUri = ValidateAndNormalizeEndpoint(settings.EndpointUrl);

        return settings.EndpointType switch
        {
            LocalAiEndpointType.Ollama => await GenerateWithOllamaAsync(baseUri, settings.ModelName, prompt, cancellationToken),
            LocalAiEndpointType.OpenAiCompatible => await GenerateWithOpenAiCompatibleAsync(baseUri, settings.ModelName, prompt, cancellationToken),
            _ => throw new InvalidOperationException("Unsupported endpoint type.")
        };
    }

    private async Task<LocalAiProbeResult> ProbeOllamaAsync(LocalAiSettings settings, CancellationToken cancellationToken)
    {
        var baseUri = ValidateAndNormalizeEndpoint(settings.EndpointUrl);
        var tagsUri = new Uri(baseUri, "/api/tags");

        using var response = await _httpClient.GetAsync(tagsUri, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return LocalAiProbeResult.Failure($"Ollama probe failed ({(int)response.StatusCode} {response.ReasonPhrase}).");
        }

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var modelCount = 0;

        try
        {
            using var json = JsonDocument.Parse(payload);
            if (json.RootElement.TryGetProperty("models", out var modelsElement) &&
                modelsElement.ValueKind == JsonValueKind.Array)
            {
                modelCount = modelsElement.GetArrayLength();
            }
        }
        catch
        {
            // Not fatal for connectivity test.
        }

        return LocalAiProbeResult.Success(modelCount > 0
            ? $"Connected to Ollama ({modelCount} model(s) visible)."
            : "Connected to Ollama.");
    }

    private async Task<LocalAiProbeResult> ProbeOpenAiCompatibleAsync(LocalAiSettings settings, CancellationToken cancellationToken)
    {
        var baseUri = ValidateAndNormalizeEndpoint(settings.EndpointUrl);
        var modelsUri = new Uri(baseUri, "/v1/models");

        using var response = await _httpClient.GetAsync(modelsUri, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return LocalAiProbeResult.Failure($"OpenAI-compatible probe failed ({(int)response.StatusCode} {response.ReasonPhrase}).");
        }

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        var modelCount = 0;

        try
        {
            using var json = JsonDocument.Parse(payload);
            if (json.RootElement.TryGetProperty("data", out var modelsElement) &&
                modelsElement.ValueKind == JsonValueKind.Array)
            {
                modelCount = modelsElement.GetArrayLength();
            }
        }
        catch
        {
            // Not fatal for connectivity test.
        }

        return LocalAiProbeResult.Success(modelCount > 0
            ? $"Connected to OpenAI-compatible server ({modelCount} model(s) visible)."
            : "Connected to OpenAI-compatible server.");
    }

    private async Task<string> GenerateWithOllamaAsync(
        Uri baseUri,
        string model,
        string prompt,
        CancellationToken cancellationToken)
    {
        var requestUri = new Uri(baseUri, "/api/chat");

        using var response = await _httpClient.PostAsJsonAsync(requestUri, new
        {
            model,
            stream = false,
            messages = new[]
            {
                new { role = "user", content = prompt }
            }
        }, cancellationToken);

        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        using var json = JsonDocument.Parse(payload);

        var content = json.RootElement
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        return content ?? string.Empty;
    }

    private async Task<string> GenerateWithOpenAiCompatibleAsync(
        Uri baseUri,
        string model,
        string prompt,
        CancellationToken cancellationToken)
    {
        var requestUri = new Uri(baseUri, "/v1/chat/completions");

        using var response = await _httpClient.PostAsJsonAsync(requestUri, new
        {
            model,
            messages = new[]
            {
                new { role = "user", content = prompt }
            },
            temperature = 0.2
        }, cancellationToken);

        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        using var json = JsonDocument.Parse(payload);

        var content = json.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        return content ?? string.Empty;
    }

    private static Uri ValidateAndNormalizeEndpoint(string? endpointUrl)
    {
        if (string.IsNullOrWhiteSpace(endpointUrl))
        {
            throw new InvalidOperationException("Endpoint URL is required.");
        }

        if (!Uri.TryCreate(endpointUrl.Trim(), UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("Endpoint URL is invalid.");
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Endpoint URL must use http:// or https://.");
        }

        if (!IsLocalHost(uri.Host))
        {
            throw new InvalidOperationException("Endpoint host must be localhost or a local-network address.");
        }

        var builder = new UriBuilder(uri)
        {
            Path = string.Empty,
            Query = string.Empty,
            Fragment = string.Empty
        };

        return builder.Uri;
    }

    private static bool IsLocalHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(host, "host.docker.internal", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!IPAddress.TryParse(host, out var ipAddress))
        {
            return false;
        }

        if (IPAddress.IsLoopback(ipAddress))
        {
            return true;
        }

        return ipAddress.AddressFamily switch
        {
            System.Net.Sockets.AddressFamily.InterNetwork => IsPrivateIpv4(ipAddress),
            System.Net.Sockets.AddressFamily.InterNetworkV6 => IsPrivateIpv6(ipAddress),
            _ => false
        };
    }

    private static bool IsPrivateIpv4(IPAddress ipAddress)
    {
        var bytes = ipAddress.GetAddressBytes();

        return bytes[0] switch
        {
            10 => true,
            172 when bytes[1] >= 16 && bytes[1] <= 31 => true,
            192 when bytes[1] == 168 => true,
            169 when bytes[1] == 254 => true,
            _ => false
        };
    }

    private static bool IsPrivateIpv6(IPAddress ipAddress)
    {
        return ipAddress.IsIPv6LinkLocal || ipAddress.IsIPv6SiteLocal ||
               (ipAddress.GetAddressBytes()[0] & 0xFE) == 0xFC;
    }
}
