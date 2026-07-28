using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Markquill.App.Models;
using Markquill.App.Services;
using Microsoft.Win32;

namespace Markquill.App;

public partial class MainWindow : Window
{
    private const int RecentFilesMax = 5;
    private const string UntitledDocumentName = "Untitled.md";

    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;

    private string? _currentFilePath;
    private bool _isDirty;
    private bool _isLoadingDocument;

    public MainWindow()
    {
        InitializeComponent();

        _settingsService = new SettingsService();
        _settings = _settingsService.Load();

        Editor.TextChanged += Editor_TextChanged;

        CreateNewDocument();
        RenderRecentFilesMenu();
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

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!EnsureSafeToDiscardChanges())
        {
            e.Cancel = true;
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
