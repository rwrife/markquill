using System.Windows;

namespace Markquill.App;

public partial class AiAssistPreviewWindow : Window
{
    public AiAssistPreviewWindow(string actionName, string originalText, string suggestedText)
    {
        InitializeComponent();

        TitleTextBlock.Text = $"{actionName} preview";
        OriginalTextBox.Text = originalText;
        SuggestedTextBox.Text = suggestedText;

        var originalChars = originalText.Length;
        var suggestedChars = suggestedText.Length;
        var originalLines = CountLines(originalText);
        var suggestedLines = CountLines(suggestedText);

        SummaryTextBlock.Text =
            $"Compare before/after and choose Accept to apply. Characters: {originalChars} → {suggestedChars}. Lines: {originalLines} → {suggestedLines}.";
    }

    public string AcceptedText => SuggestedTextBox.Text;

    private void AcceptButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private static int CountLines(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        return text.Split('\n').Length;
    }
}
