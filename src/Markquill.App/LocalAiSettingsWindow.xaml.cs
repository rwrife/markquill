using System.Windows;
using System.Windows.Media;
using Markquill.App.Models;
using Markquill.App.Services;

namespace Markquill.App;

public partial class LocalAiSettingsWindow : Window
{
    private static readonly IReadOnlyList<EndpointTypeOption> EndpointOptions = new[]
    {
        new EndpointTypeOption(LocalAiEndpointType.Ollama, "Ollama (native API)"),
        new EndpointTypeOption(LocalAiEndpointType.OpenAiCompatible, "llama.cpp / OpenAI-compatible")
    };

    private readonly ILocalAiClient _localAiClient;

    public LocalAiSettingsWindow(LocalAiSettings settings, ILocalAiClient localAiClient)
    {
        InitializeComponent();

        _localAiClient = localAiClient;
        EndpointTypeComboBox.ItemsSource = EndpointOptions;

        EndpointTypeComboBox.SelectedValue = settings.EndpointType;
        EndpointUrlTextBox.Text = settings.EndpointUrl;
        ModelNameTextBox.Text = settings.ModelName;

        EndpointTypeComboBox.SelectionChanged += EndpointTypeComboBox_SelectionChanged;
    }

    public LocalAiSettings UpdatedSettings { get; private set; } = new();

    private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildSettingsFromInputs(out var settings, out var validationError))
        {
            ShowConnectionStatus(validationError, isSuccess: false);
            return;
        }

        TestConnectionButton.IsEnabled = false;
        ShowConnectionStatus("Testing connection...", isSuccess: true);

        try
        {
            var result = await _localAiClient.ProbeAsync(settings);
            ShowConnectionStatus(result.Message, result.IsSuccess);
        }
        catch (Exception ex)
        {
            ShowConnectionStatus(ex.Message, isSuccess: false);
        }
        finally
        {
            TestConnectionButton.IsEnabled = true;
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBuildSettingsFromInputs(out var settings, out var validationError))
        {
            MessageBox.Show(this,
                validationError,
                "markquill",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        UpdatedSettings = settings;
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void EndpointTypeComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (EndpointTypeComboBox.SelectedValue is not LocalAiEndpointType endpointType)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(EndpointUrlTextBox.Text))
        {
            return;
        }

        EndpointUrlTextBox.Text = endpointType switch
        {
            LocalAiEndpointType.Ollama => "http://localhost:11434",
            LocalAiEndpointType.OpenAiCompatible => "http://localhost:8080",
            _ => EndpointUrlTextBox.Text
        };
    }

    private bool TryBuildSettingsFromInputs(out LocalAiSettings settings, out string validationError)
    {
        settings = new LocalAiSettings();
        validationError = string.Empty;

        if (EndpointTypeComboBox.SelectedValue is not LocalAiEndpointType endpointType)
        {
            validationError = "Choose an endpoint type.";
            return false;
        }

        var endpointUrl = EndpointUrlTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(endpointUrl))
        {
            validationError = "Endpoint URL is required.";
            return false;
        }

        if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out _))
        {
            validationError = "Endpoint URL is invalid.";
            return false;
        }

        var modelName = ModelNameTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(modelName))
        {
            validationError = "Model name is required.";
            return false;
        }

        settings = new LocalAiSettings
        {
            EndpointType = endpointType,
            EndpointUrl = endpointUrl,
            ModelName = modelName,
            RequestTimeoutSeconds = 8
        };

        return true;
    }

    private void ShowConnectionStatus(string message, bool isSuccess)
    {
        ConnectionStatusTextBlock.Text = message;
        ConnectionStatusTextBlock.Foreground = isSuccess
            ? Brushes.ForestGreen
            : Brushes.Firebrick;
    }

    private sealed record EndpointTypeOption(LocalAiEndpointType Type, string Label);
}
