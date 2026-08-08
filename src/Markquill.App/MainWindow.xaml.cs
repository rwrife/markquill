using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Markdig;
using Markquill.App.Models;
using Markquill.App.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Markquill.App;

public partial class MainWindow : Window
{
    public static readonly RoutedUICommand TogglePreviewCommand = new(
        "Toggle Preview",
        nameof(TogglePreviewCommand),
        typeof(MainWindow));

    public static readonly RoutedUICommand AiTightenCommand = new(
        "Tighten Writing",
        nameof(AiTightenCommand),
        typeof(MainWindow));

    public static readonly RoutedUICommand AiSummarizeCommand = new(
        "Summarize Selection",
        nameof(AiSummarizeCommand),
        typeof(MainWindow));

    public static readonly RoutedUICommand AiSuggestHeadingCommand = new(
        "Suggest Heading",
        nameof(AiSuggestHeadingCommand),
        typeof(MainWindow));

    public static readonly RoutedUICommand AiFixGrammarCommand = new(
        "Fix Grammar",
        nameof(AiFixGrammarCommand),
        typeof(MainWindow));

    private const int RecentFilesMax = 5;
    private const string UntitledDocumentName = "Untitled.md";
    private const int PreviewDebounceMilliseconds = 200;
    private const string SnippetCaretMarker = "$0";

    private readonly SettingsService _settingsService;
    private readonly SnippetService _snippetService;
    private readonly ILocalAiClient _localAiClient;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _previewDebounceTimer;
    private readonly MarkdownPipeline _markdownPipeline;

    private IReadOnlyList<SnippetDefinition> _allSnippets = Array.Empty<SnippetDefinition>();
    private string? _currentFilePath;
    private bool _isDirty;
    private bool _isLoadingDocument;
    private bool _isPreviewVisible = true;
    private bool _webViewReady;
    private bool _previewShellReady;
    private DateTime _ignoreEditorScrollUntilUtc = DateTime.MinValue;
    private DateTime _ignorePreviewScrollUntilUtc = DateTime.MinValue;
    private GridLength _previewColumnWidth = new(1, GridUnitType.Star);
    private bool _isLocalAiAvailable;
    private bool _isAiAssistInProgress;

    public MainWindow()
    {
        InitializeComponent();

        _settingsService = new SettingsService();
        _snippetService = new SnippetService();
        _localAiClient = new LocalAiClient();
        _settings = _settingsService.Load();
        _allSnippets = _snippetService.LoadAllSnippets();

        _markdownPipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .Build();

        _previewDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(PreviewDebounceMilliseconds)
        };
        _previewDebounceTimer.Tick += PreviewDebounceTimer_Tick;

        Editor.TextChanged += Editor_TextChanged;
        Editor.TextArea.TextView.ScrollOffsetChanged += EditorTextView_ScrollOffsetChanged;
        Editor.TextArea.TextEntered += EditorTextArea_TextEntered;
        Editor.TextArea.PreviewKeyDown += EditorTextArea_PreviewKeyDown;
        Editor.TextArea.Caret.PositionChanged += Caret_PositionChanged;

        CreateNewDocument();
        RenderRecentFilesMenu();
        UpdatePreviewVisibility();
        ApplyLocalAiAvailability(false);

        _ = InitializePreviewAsync();
        _ = InitializeLocalAiAvailabilityAsync();
    }

    private void NewCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        CreateNewDocument();
    }

    private void OpenCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        OpenDocumentFromDialog();
    }

    private void SaveCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        SaveDocument();
    }

    private void SaveAsCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        SaveDocumentAs();
    }

    private void TogglePreviewCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        _isPreviewVisible = !_isPreviewVisible;
        UpdatePreviewVisibility();

        if (_isPreviewVisible)
        {
            SchedulePreviewRender();
            _ = SyncPreviewScrollToEditorAsync();
            SetStatus("Preview shown");
            return;
        }

        SetStatus("Preview hidden");
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void SnippetSettingsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SnippetSettingsWindow(_snippetService.LoadCustomSnippets())
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        _snippetService.SaveCustomSnippets(dialog.CustomSnippets);
        ReloadSnippets();
        SetStatus("Snippet settings saved");
    }

    private async void LocalAiSettingsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new LocalAiSettingsWindow(_settings.LocalAi, _localAiClient)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        _settings.LocalAi = dialog.UpdatedSettings;
        _settingsService.Save(_settings);
        SetStatus("Local AI settings saved");

        await RefreshLocalAiAvailabilityAsync(showSuccessStatus: true);
    }

    private void AiAssistCommand_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = _isLocalAiAvailable &&
                       !_isAiAssistInProgress &&
                       Editor.SelectionLength > 0;
        e.Handled = true;
    }

    private async void AiAssistCommand_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (!TryResolveAiAssistCommand(e.Command, out var action))
        {
            return;
        }

        var selectionStart = Editor.SelectionStart;
        var selectionLength = Editor.SelectionLength;
        if (selectionLength <= 0)
        {
            SetStatus($"{action.DisplayName}: select text first.");
            return;
        }

        var selectedText = Editor.SelectedText;
        if (string.IsNullOrWhiteSpace(selectedText))
        {
            SetStatus($"{action.DisplayName}: selection is empty.");
            return;
        }

        _isAiAssistInProgress = true;
        CommandManager.InvalidateRequerySuggested();
        SetStatus($"{action.DisplayName}: generating suggestion...");

        try
        {
            var timeoutSeconds = Math.Clamp(_settings.LocalAi.RequestTimeoutSeconds, 2, 60);
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));

            var prompt = BuildAiAssistPrompt(action, selectedText);
            var generatedText = await _localAiClient.GenerateAsync(_settings.LocalAi, prompt, timeoutCts.Token);

            if (string.IsNullOrWhiteSpace(generatedText))
            {
                SetStatus($"{action.DisplayName}: model returned an empty response.");
                return;
            }

            var suggestion = generatedText.TrimEnd();

            var previewDialog = new AiAssistPreviewWindow(action.DisplayName, selectedText, suggestion)
            {
                Owner = this
            };

            if (previewDialog.ShowDialog() != true)
            {
                SetStatus($"{action.DisplayName}: canceled.");
                return;
            }

            if (!TryReplaceSelection(selectionStart, selectionLength, previewDialog.AcceptedText))
            {
                SetStatus($"{action.DisplayName}: selection changed before apply. Please retry.");
                return;
            }

            SetStatus($"{action.DisplayName}: applied.");
        }
        catch (OperationCanceledException)
        {
            SetStatus($"{action.DisplayName} timed out. Try a shorter selection or check Local AI settings.");
        }
        catch (Exception ex)
        {
            SetStatus($"{action.DisplayName} failed: {ex.Message}");
        }
        finally
        {
            _isAiAssistInProgress = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private static bool TryResolveAiAssistCommand(ICommand command, out AiAssistAction action)
    {
        if (ReferenceEquals(command, AiTightenCommand))
        {
            action = new AiAssistAction(
                "Tighten writing",
                "Rewrite the selected text to be clearer and more concise while preserving meaning and tone.",
                "Return only the rewritten text. Do not include explanations.");
            return true;
        }

        if (ReferenceEquals(command, AiSummarizeCommand))
        {
            action = new AiAssistAction(
                "Summarize selection",
                "Summarize the selected text into a short TL;DR paragraph.",
                "Return only the summary text. Do not include explanations.");
            return true;
        }

        if (ReferenceEquals(command, AiSuggestHeadingCommand))
        {
            action = new AiAssistAction(
                "Suggest heading",
                "Write one concise heading that best matches the selected text.",
                "Return exactly one Markdown heading line starting with '# '.");
            return true;
        }

        if (ReferenceEquals(command, AiFixGrammarCommand))
        {
            action = new AiAssistAction(
                "Fix grammar",
                "Correct grammar, spelling, and punctuation while preserving wording and intent.",
                "Return only the corrected text. Do not include explanations.");
            return true;
        }

        action = default!;
        return false;
    }

    private static string BuildAiAssistPrompt(AiAssistAction action, string selectedText)
    {
        return $"""
               Instruction: {action.Instruction}
               {action.OutputConstraint}

               Selected text:
               <<<
               {selectedText}
               >>>
               """;
    }

    private bool TryReplaceSelection(int expectedSelectionStart, int expectedSelectionLength, string replacementText)
    {
        if (Editor.SelectionStart != expectedSelectionStart || Editor.SelectionLength != expectedSelectionLength)
        {
            return false;
        }

        var document = Editor.Document;
        if (document is null)
        {
            return false;
        }

        document.Replace(expectedSelectionStart, expectedSelectionLength, replacementText);
        Editor.Select(expectedSelectionStart, replacementText.Length);
        return true;
    }

    private sealed record AiAssistAction(string DisplayName, string Instruction, string OutputConstraint);

    private void SnippetListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TryExpandSnippetFromSelection())
        {
            e.Handled = true;
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!EnsureSafeToDiscardChanges())
        {
            e.Cancel = true;
        }
    }

    private async Task InitializeLocalAiAvailabilityAsync()
    {
        await RefreshLocalAiAvailabilityAsync(showSuccessStatus: false);
    }

    private async Task RefreshLocalAiAvailabilityAsync(bool showSuccessStatus)
    {
        var probeResult = await _localAiClient.ProbeAsync(_settings.LocalAi);
        ApplyLocalAiAvailability(probeResult.IsSuccess);

        if (probeResult.IsSuccess)
        {
            if (showSuccessStatus)
            {
                SetStatus(probeResult.Message);
            }

            return;
        }

        SetStatus($"Local AI unavailable: {probeResult.Message}");
    }

    private void ApplyLocalAiAvailability(bool isAvailable)
    {
        _isLocalAiAvailable = isAvailable;
        AiMenuItem.Visibility = isAvailable ? Visibility.Visible : Visibility.Collapsed;
        AiMenuItem.IsEnabled = isAvailable;
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task InitializePreviewAsync()
    {
        try
        {
            await PreviewWebView.EnsureCoreWebView2Async();
            _webViewReady = true;

            PreviewWebView.NavigationCompleted += PreviewWebView_NavigationCompleted;
            PreviewWebView.CoreWebView2.WebMessageReceived += CoreWebView2_WebMessageReceived;
            PreviewWebView.NavigateToString(BuildPreviewShellHtml());
        }
        catch (Exception ex)
        {
            _isPreviewVisible = false;
            UpdatePreviewVisibility();
            SetStatus($"Preview unavailable: {ex.Message}");
        }
    }

    private void PreviewWebView_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            SetStatus($"Preview failed to load (error: {e.WebErrorStatus})");
            return;
        }

        _previewShellReady = true;
        RenderPreviewNow();
        _ = SyncPreviewScrollToEditorAsync();
    }

    private void CoreWebView2_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (DateTime.UtcNow < _ignorePreviewScrollUntilUtc)
        {
            return;
        }

        try
        {
            using var message = JsonDocument.Parse(e.WebMessageAsJson);
            var root = message.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (!root.TryGetProperty("type", out var typeProperty) ||
                !string.Equals(typeProperty.GetString(), "previewScroll", StringComparison.Ordinal))
            {
                return;
            }

            if (!root.TryGetProperty("ratio", out var ratioProperty) || !ratioProperty.TryGetDouble(out var ratio))
            {
                return;
            }

            SyncEditorScrollToPreview(ratio);
        }
        catch
        {
            // Ignore malformed web messages.
        }
    }

    private void CreateNewDocument()
    {
        if (!EnsureSafeToDiscardChanges())
        {
            return;
        }

        _currentFilePath = null;
        LoadText(string.Empty);
        SetDirty(false);
        SetStatus("New document");
    }

    private void OpenDocumentFromDialog()
    {
        if (!EnsureSafeToDiscardChanges())
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Filter = "Markdown Files (*.md)|*.md|Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        OpenDocument(dialog.FileName);
    }

    private void OpenDocument(string path)
    {
        if (!File.Exists(path))
        {
            MessageBox.Show(this,
                $"File not found:\n{path}",
                "markquill",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        var text = File.ReadAllText(path);
        _currentFilePath = path;

        LoadText(text);
        SetDirty(false);
        TouchRecentFile(path);
        SetStatus($"Opened: {path}");
    }

    private bool SaveDocument()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath))
        {
            return SaveDocumentAs();
        }

        WriteCurrentTextToPath(_currentFilePath);
        return true;
    }

    private bool SaveDocumentAs()
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Markdown Files (*.md)|*.md|Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
            AddExtension = true,
            DefaultExt = ".md",
            FileName = string.IsNullOrWhiteSpace(_currentFilePath)
                ? UntitledDocumentName
                : Path.GetFileName(_currentFilePath)
        };

        if (dialog.ShowDialog(this) != true)
        {
            return false;
        }

        _currentFilePath = dialog.FileName;
        WriteCurrentTextToPath(_currentFilePath);
        return true;
    }

    private void WriteCurrentTextToPath(string path)
    {
        File.WriteAllText(path, Editor.Text, Encoding.UTF8);
        SetDirty(false);
        TouchRecentFile(path);
        SetStatus($"Saved: {path}");
    }

    private bool EnsureSafeToDiscardChanges()
    {
        if (!_isDirty)
        {
            return true;
        }

        var fileName = string.IsNullOrWhiteSpace(_currentFilePath)
            ? UntitledDocumentName
            : Path.GetFileName(_currentFilePath);

        var result = MessageBox.Show(this,
            $"Save changes to {fileName}?",
            "markquill",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Yes);

        return result switch
        {
            MessageBoxResult.Yes => SaveDocument(),
            MessageBoxResult.No => true,
            _ => false
        };
    }

    private void Editor_TextChanged(object? sender, EventArgs e)
    {
        if (_isLoadingDocument)
        {
            return;
        }

        if (!_isDirty)
        {
            SetDirty(true);
        }

        SchedulePreviewRender();
        UpdateSnippetPicker();
    }

    private void EditorTextArea_TextEntered(object? sender, TextCompositionEventArgs e)
    {
        UpdateSnippetPicker();
    }

    private void Caret_PositionChanged(object? sender, EventArgs e)
    {
        UpdateSnippetPicker();
    }

    private void EditorTextArea_PreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && SnippetPopup.IsOpen)
        {
            HideSnippetPicker();
            e.Handled = true;
            return;
        }

        if (SnippetPopup.IsOpen && (e.Key == Key.Down || e.Key == Key.Up))
        {
            if (SnippetListBox.Items.Count == 0)
            {
                return;
            }

            var delta = e.Key == Key.Down ? 1 : -1;
            var currentIndex = Math.Max(SnippetListBox.SelectedIndex, 0);
            var nextIndex = Math.Clamp(currentIndex + delta, 0, SnippetListBox.Items.Count - 1);
            SnippetListBox.SelectedIndex = nextIndex;
            SnippetListBox.ScrollIntoView(SnippetListBox.SelectedItem);
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Tab && e.Key != Key.Enter)
        {
            return;
        }

        if (TryExpandSnippetFromSelection() || TryExpandSnippetFromExactMatch())
        {
            e.Handled = true;
        }
    }

    private void EditorTextView_ScrollOffsetChanged(object? sender, EventArgs e)
    {
        if (DateTime.UtcNow < _ignoreEditorScrollUntilUtc)
        {
            return;
        }

        if (!_isPreviewVisible)
        {
            return;
        }

        _ = SyncPreviewScrollToEditorAsync();
    }

    private void PreviewDebounceTimer_Tick(object? sender, EventArgs e)
    {
        _previewDebounceTimer.Stop();
        RenderPreviewNow();
    }

    private void LoadText(string text)
    {
        _isLoadingDocument = true;
        try
        {
            Editor.Text = text;
            Editor.CaretOffset = 0;
        }
        finally
        {
            _isLoadingDocument = false;
        }

        SchedulePreviewRender();
        HideSnippetPicker();
    }

    private void SetDirty(bool isDirty)
    {
        _isDirty = isDirty;
        UpdateWindowTitle();
    }

    private void UpdateWindowTitle()
    {
        var fileName = string.IsNullOrWhiteSpace(_currentFilePath)
            ? UntitledDocumentName
            : Path.GetFileName(_currentFilePath);

        var dirtyMarker = _isDirty ? "*" : string.Empty;
        Title = $"{fileName}{dirtyMarker} - markquill";
    }

    private void SetStatus(string status)
    {
        StatusTextBlock.Text = status;
    }

    private void ReloadSnippets()
    {
        _allSnippets = _snippetService.LoadAllSnippets();
        UpdateSnippetPicker();
    }

    private void UpdateSnippetPicker()
    {
        if (_allSnippets.Count == 0)
        {
            HideSnippetPicker();
            return;
        }

        var slashQuery = TryGetActiveSlashQuery();
        if (slashQuery is null)
        {
            HideSnippetPicker();
            return;
        }

        var matches = _allSnippets
            .Where(snippet => snippet.Name.Contains(slashQuery.Value.Query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(snippet => snippet.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (matches.Count == 0)
        {
            HideSnippetPicker();
            return;
        }

        SnippetListBox.ItemsSource = matches;
        SnippetListBox.SelectedIndex = 0;
        SnippetPopupHintTextBlock.Text = string.IsNullOrWhiteSpace(slashQuery.Value.Query)
            ? "Choose a snippet"
            : $"Snippets matching /{slashQuery.Value.Query}";

        PlaceSnippetPopupNearCaret();
        SnippetPopup.IsOpen = true;
    }

    private void HideSnippetPicker()
    {
        SnippetPopup.IsOpen = false;
        SnippetListBox.ItemsSource = null;
    }

    private bool TryExpandSnippetFromSelection()
    {
        if (!SnippetPopup.IsOpen || SnippetListBox.SelectedItem is not SnippetDefinition selected)
        {
            return false;
        }

        return TryExpandSnippet(selected.Name);
    }

    private bool TryExpandSnippetFromExactMatch()
    {
        var slashQuery = TryGetActiveSlashQuery();
        if (slashQuery is null)
        {
            return false;
        }

        var matched = _allSnippets.FirstOrDefault(snippet =>
            string.Equals(snippet.Name, slashQuery.Value.Query, StringComparison.OrdinalIgnoreCase));

        if (matched is null)
        {
            return false;
        }

        return TryExpandSnippet(matched.Name);
    }

    private bool TryExpandSnippet(string snippetName)
    {
        var slashQuery = TryGetActiveSlashQuery();
        if (slashQuery is null)
        {
            return false;
        }

        var snippet = _allSnippets.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, snippetName, StringComparison.OrdinalIgnoreCase));

        if (snippet is null)
        {
            return false;
        }

        var document = Editor.Document;
        if (document is null)
        {
            return false;
        }

        var snippetText = snippet.Content ?? string.Empty;
        var caretMarkerOffset = snippetText.IndexOf(SnippetCaretMarker, StringComparison.Ordinal);
        if (caretMarkerOffset >= 0)
        {
            snippetText = snippetText.Replace(SnippetCaretMarker, string.Empty, StringComparison.Ordinal);
        }

        var startOffset = slashQuery.Value.StartOffset;
        var length = Editor.CaretOffset - startOffset;
        document.Replace(startOffset, length, snippetText);

        Editor.CaretOffset = caretMarkerOffset >= 0
            ? startOffset + caretMarkerOffset
            : startOffset + snippetText.Length;

        HideSnippetPicker();
        SetStatus($"Expanded snippet /{snippet.Name}");
        return true;
    }

    private (int StartOffset, string Query)? TryGetActiveSlashQuery()
    {
        var caretOffset = Editor.CaretOffset;
        var text = Editor.Text;

        if (string.IsNullOrEmpty(text) || caretOffset <= 0 || caretOffset > text.Length)
        {
            return null;
        }

        var tokenStart = caretOffset - 1;
        while (tokenStart >= 0)
        {
            var ch = text[tokenStart];
            if (char.IsWhiteSpace(ch))
            {
                break;
            }

            tokenStart--;
        }

        tokenStart++;

        if (tokenStart >= text.Length || text[tokenStart] != '/')
        {
            return null;
        }

        var tokenLength = caretOffset - tokenStart;
        if (tokenLength <= 1)
        {
            return (tokenStart, string.Empty);
        }

        var query = text.Substring(tokenStart + 1, tokenLength - 1);

        if (query.Any(ch => char.IsWhiteSpace(ch) || ch == '/'))
        {
            return null;
        }

        return (tokenStart, query);
    }

    private void PlaceSnippetPopupNearCaret()
    {
        try
        {
            Editor.TextArea.TextView.EnsureVisualLines();
            var caretRect = Editor.TextArea.Caret.CalculateCaretRectangle();
            var caretPoint = Editor.TextArea.TextView.TranslatePoint(
                new Point(caretRect.X, caretRect.Bottom),
                Editor);

            SnippetPopup.HorizontalOffset = Math.Max(caretPoint.X + 4, 0);
            SnippetPopup.VerticalOffset = Math.Max(caretPoint.Y + 12, 0);
        }
        catch
        {
            SnippetPopup.HorizontalOffset = 16;
            SnippetPopup.VerticalOffset = 40;
        }
    }

    private void SchedulePreviewRender()
    {
        if (!_isPreviewVisible || !_previewShellReady)
        {
            return;
        }

        _previewDebounceTimer.Stop();
        _previewDebounceTimer.Start();
    }

    private async void RenderPreviewNow()
    {
        if (!_webViewReady || !_previewShellReady)
        {
            return;
        }

        var markdown = Editor.Text ?? string.Empty;
        var html = Markdown.ToHtml(markdown, _markdownPipeline);
        var serializedHtml = JsonSerializer.Serialize(html);

        try
        {
            await PreviewWebView.ExecuteScriptAsync($"window.__markquill && window.__markquill.setContent({serializedHtml});");
            await SyncPreviewScrollToEditorAsync();
        }
        catch
        {
            // Ignore rendering errors from transient WebView state.
        }
    }

    private async Task SyncPreviewScrollToEditorAsync()
    {
        if (!_isPreviewVisible || !_previewShellReady)
        {
            return;
        }

        var ratio = GetEditorScrollRatio();
        _ignorePreviewScrollUntilUtc = DateTime.UtcNow.AddMilliseconds(150);
        var ratioLiteral = ratio.ToString("0.######", CultureInfo.InvariantCulture);

        try
        {
            await PreviewWebView.ExecuteScriptAsync($"window.__markquill && window.__markquill.setScrollRatio({ratioLiteral});");
        }
        catch
        {
            // Ignore rendering errors from transient WebView state.
        }
    }

    private double GetEditorScrollRatio()
    {
        var lineCount = Editor.Document?.LineCount ?? 0;
        if (lineCount <= 1)
        {
            return 0;
        }

        var textView = Editor.TextArea.TextView;
        var firstVisibleDocumentLine = textView.GetDocumentLineByVisualTop(textView.ScrollOffset.Y);
        var firstVisibleLine = firstVisibleDocumentLine?.LineNumber ?? 1;
        firstVisibleLine = Math.Max(1, Math.Min(lineCount, firstVisibleLine));

        return (firstVisibleLine - 1d) / (lineCount - 1d);
    }

    private void SyncEditorScrollToPreview(double ratio)
    {
        var document = Editor.Document;
        if (document is null || document.LineCount <= 1)
        {
            return;
        }

        var clampedRatio = Math.Clamp(ratio, 0d, 1d);
        var targetLine = (int)Math.Round(clampedRatio * (document.LineCount - 1)) + 1;

        _ignoreEditorScrollUntilUtc = DateTime.UtcNow.AddMilliseconds(150);
        Editor.ScrollToLine(targetLine);
    }

    private void UpdatePreviewVisibility()
    {
        if (_isPreviewVisible)
        {
            if (PreviewColumn.Width.Value == 0)
            {
                PreviewColumn.Width = _previewColumnWidth;
            }

            PreviewSplitterColumn.Width = new GridLength(6);
            PreviewSplitter.Visibility = Visibility.Visible;
            PreviewWebView.Visibility = Visibility.Visible;
            return;
        }

        if (PreviewColumn.Width.Value > 0)
        {
            _previewColumnWidth = PreviewColumn.Width;
        }

        PreviewColumn.Width = new GridLength(0);
        PreviewSplitterColumn.Width = new GridLength(0);
        PreviewSplitter.Visibility = Visibility.Collapsed;
        PreviewWebView.Visibility = Visibility.Collapsed;
    }

    private static string BuildPreviewShellHtml()
    {
        return """
               <!doctype html>
               <html lang="en">
               <head>
                 <meta charset="utf-8" />
                 <meta name="viewport" content="width=device-width, initial-scale=1" />
                 <style>
                   :root {
                     color-scheme: light dark;
                     --bg-light: #ffffff;
                     --fg-light: #1f2328;
                     --bg-dark: #0d1117;
                     --fg-dark: #e6edf3;
                     --muted-light: #57606a;
                     --muted-dark: #8b949e;
                     --border-light: #d0d7de;
                     --border-dark: #30363d;
                     --code-light: #f6f8fa;
                     --code-dark: #161b22;
                     --link: #2f81f7;
                   }

                   body {
                     margin: 0;
                     padding: 20px 24px;
                     line-height: 1.6;
                     font-family: "Segoe UI", system-ui, -apple-system, sans-serif;
                     background: var(--bg-light);
                     color: var(--fg-light);
                   }

                   @media (prefers-color-scheme: dark) {
                     body {
                       background: var(--bg-dark);
                       color: var(--fg-dark);
                     }
                   }

                   #content {
                     max-width: 980px;
                     margin: 0 auto;
                     overflow-wrap: anywhere;
                   }

                   #content:empty::before {
                     content: "Live preview will appear here as you type.";
                     color: var(--muted-light);
                     font-style: italic;
                   }

                   @media (prefers-color-scheme: dark) {
                     #content:empty::before {
                       color: var(--muted-dark);
                     }
                   }

                   pre,
                   code {
                     font-family: "Cascadia Code", "Consolas", ui-monospace, monospace;
                   }

                   pre {
                     padding: 12px;
                     border-radius: 8px;
                     border: 1px solid var(--border-light);
                     background: var(--code-light);
                     overflow-x: auto;
                   }

                   code {
                     background: color-mix(in srgb, var(--code-light) 85%, transparent);
                     border-radius: 4px;
                     padding: 0.1em 0.35em;
                   }

                   @media (prefers-color-scheme: dark) {
                     pre {
                       border-color: var(--border-dark);
                       background: var(--code-dark);
                     }

                     code {
                       background: color-mix(in srgb, var(--code-dark) 85%, transparent);
                     }
                   }

                   table {
                     border-collapse: collapse;
                     width: 100%;
                     margin: 1rem 0;
                   }

                   th,
                   td {
                     border: 1px solid var(--border-light);
                     padding: 0.4rem 0.6rem;
                     text-align: left;
                   }

                   @media (prefers-color-scheme: dark) {
                     th,
                     td {
                       border-color: var(--border-dark);
                     }
                   }

                   blockquote {
                     margin: 1rem 0;
                     padding-left: 1rem;
                     border-left: 4px solid var(--border-light);
                     color: var(--muted-light);
                   }

                   @media (prefers-color-scheme: dark) {
                     blockquote {
                       border-left-color: var(--border-dark);
                       color: var(--muted-dark);
                     }
                   }

                   a {
                     color: var(--link);
                   }
                 </style>
               </head>
               <body>
                 <article id="content"></article>

                 <script>
                   const root = document.documentElement;

                   window.__markquill = {
                     setContent(html) {
                       const container = document.getElementById("content");
                       container.innerHTML = html;
                     },
                     setScrollRatio(ratio) {
                       const normalized = Math.min(Math.max(Number(ratio) || 0, 0), 1);
                       const maxScroll = Math.max(root.scrollHeight - window.innerHeight, 0);
                       window.scrollTo({ top: normalized * maxScroll, behavior: "auto" });
                     }
                   };

                   let scrollRafPending = false;
                   window.addEventListener("scroll", () => {
                     if (scrollRafPending) {
                       return;
                     }

                     scrollRafPending = true;
                     window.requestAnimationFrame(() => {
                       scrollRafPending = false;

                       const maxScroll = Math.max(root.scrollHeight - window.innerHeight, 1);
                       const ratio = Math.min(Math.max(window.scrollY / maxScroll, 0), 1);
                       if (window.chrome && window.chrome.webview) {
                         window.chrome.webview.postMessage({ type: "previewScroll", ratio });
                       }
                     });
                   }, { passive: true });
                 </script>
               </body>
               </html>
               """;
    }

    private void TouchRecentFile(string path)
    {
        _settings.RecentFiles.RemoveAll(existing =>
            string.Equals(existing, path, StringComparison.OrdinalIgnoreCase));

        _settings.RecentFiles.Insert(0, path);

        if (_settings.RecentFiles.Count > RecentFilesMax)
        {
            _settings.RecentFiles.RemoveRange(RecentFilesMax, _settings.RecentFiles.Count - RecentFilesMax);
        }

        _settingsService.Save(_settings);
        RenderRecentFilesMenu();
    }

    private void RenderRecentFilesMenu()
    {
        RecentFilesMenuItem.Items.Clear();

        if (_settings.RecentFiles.Count == 0)
        {
            RecentFilesMenuItem.Items.Add(new MenuItem
            {
                Header = "(No recent files)",
                IsEnabled = false
            });
            return;
        }

        for (var index = 0; index < _settings.RecentFiles.Count; index++)
        {
            var path = _settings.RecentFiles[index];
            var item = new MenuItem
            {
                Header = $"_{index + 1} {path}",
                Tag = path
            };
            item.Click += RecentFileMenuItem_Click;
            RecentFilesMenuItem.Items.Add(item);
        }
    }

    private void RecentFileMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menuItem || menuItem.Tag is not string path)
        {
            return;
        }

        if (!EnsureSafeToDiscardChanges())
        {
            return;
        }

        if (!File.Exists(path))
        {
            MessageBox.Show(this,
                $"Recent file no longer exists:\n{path}",
                "markquill",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            _settings.RecentFiles.RemoveAll(existing =>
                string.Equals(existing, path, StringComparison.OrdinalIgnoreCase));
            _settingsService.Save(_settings);
            RenderRecentFilesMenu();
            return;
        }

        OpenDocument(path);
    }
}
