using System.Collections.ObjectModel;
using System.Windows;
using Markquill.App.Models;

namespace Markquill.App;

public partial class SnippetSettingsWindow : Window
{
    private readonly ObservableCollection<SnippetDefinition> _editableSnippets;

    public SnippetSettingsWindow(IEnumerable<SnippetDefinition> customSnippets)
    {
        InitializeComponent();

        _editableSnippets = new ObservableCollection<SnippetDefinition>(
            customSnippets.Select(snippet => new SnippetDefinition
            {
                Name = snippet.Name,
                Content = snippet.Content,
                IsBuiltIn = false
            }));

        SnippetsGrid.ItemsSource = _editableSnippets;
    }

    public IReadOnlyList<SnippetDefinition> CustomSnippets => _editableSnippets
        .Where(snippet => !string.IsNullOrWhiteSpace(snippet.Name))
        .Select(snippet => new SnippetDefinition
        {
            Name = snippet.Name.Trim(),
            Content = snippet.Content ?? string.Empty,
            IsBuiltIn = false
        })
        .ToList();

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        SnippetsGrid.CommitEdit();
        SnippetsGrid.CommitEdit();

        var emptyNameSnippet = _editableSnippets.FirstOrDefault(snippet =>
            !string.IsNullOrWhiteSpace(snippet.Content) && string.IsNullOrWhiteSpace(snippet.Name));

        if (emptyNameSnippet is not null)
        {
            MessageBox.Show(this,
                "Every snippet with content must have a name.",
                "markquill",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var duplicate = _editableSnippets
            .Where(snippet => !string.IsNullOrWhiteSpace(snippet.Name))
            .GroupBy(snippet => snippet.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
        {
            MessageBox.Show(this,
                $"Duplicate snippet name: {duplicate.Key}",
                "markquill",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
