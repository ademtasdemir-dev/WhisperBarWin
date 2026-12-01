using System.Windows;
using System.Windows.Input;

namespace WhisperBarWin.UI;

public partial class PreviewConfirmWindow : Window
{
    public string? ConfirmedText { get; private set; }

    public PreviewConfirmWindow(string text, string detectedLanguage)
    {
        InitializeComponent();
        TranscriptBox.Text = text;
        TranscriptBox.CaretIndex = text.Length;
        LanguageText.Text = string.IsNullOrWhiteSpace(detectedLanguage)
            ? "LOKAL"
            : detectedLanguage.ToUpperInvariant();

        Loaded += (_, _) =>
        {
            Activate();
            TranscriptBox.Focus();
        };
    }

    private void InsertButton_Click(object sender, RoutedEventArgs e)
    {
        ConfirmedText = TranscriptBox.Text;
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        ConfirmedText = null;
        DialogResult = false;
        Close();
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelButton_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            InsertButton_Click(sender, e);
            e.Handled = true;
        }
    }
}
