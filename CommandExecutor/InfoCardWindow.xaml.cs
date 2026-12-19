using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Jarvis.Core;

namespace CommandExecutor;

public partial class InfoCardWindow : Window
{
    private readonly Action _edit;
    public Guid EntryId { get; }

    public InfoCardWindow(WordEntry entry, Action edit)
    {
        _edit = edit;
        EntryId = entry.Id;
        InitializeComponent();
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        DataContext = entry;
        Title = $"{entry.Word} · Jarvis";
        LanguageName.Text = Languages.Supported[entry.Language];
        Term.DataContext = new TextPair(entry.Word, string.Join(" · ", entry.Aliases.Prepend(entry.Translation)));
        Meaning.DataContext = entry.Description.Foreign.Length > 0
            ? entry.Description : entry.Description with { Foreign = "No description yet. Add one in Edit." };
        if (entry.Pronunciation.Length == 0) Pronunciation.Visibility = Visibility.Collapsed;
        Phrases.IsEnabled = entry.Phrases.Length > 0;
        Sentences.IsEnabled = entry.Sentences.Length > 0;
    }

    private void CardKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control) _edit();
    }

    private void FitOnScreen(object sender, SizeChangedEventArgs e)
    {
        // Preserve a dragged card's position until an expanded section would fall below the taskbar.
        if (!IsLoaded || !e.HeightChanged || e.NewSize.Height <= e.PreviousSize.Height) return;
        var source = (HwndSource)PresentationSource.FromVisual(this);
        var area = System.Windows.Forms.Screen.FromHandle(source.Handle).WorkingArea;
        var scale = source.CompositionTarget.TransformFromDevice.M22;
        MaxHeight = area.Height * scale;
        if (Top + ActualHeight > area.Bottom * scale)
            Top = Math.Max(area.Top * scale, area.Bottom * scale - ActualHeight);
    }

    private void DragCard(object sender, MouseButtonEventArgs e) => DragMove();
    private void EditClick(object sender, RoutedEventArgs e) => _edit();
    private void CloseClick(object sender, RoutedEventArgs e) => Close();
}
