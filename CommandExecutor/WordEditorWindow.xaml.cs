using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Jarvis.Core;

namespace CommandExecutor;

public partial class WordEditorWindow : Window
{
    private readonly WordEntry _original;
    private readonly Func<WordEntry, WordEntry> _save;
    private readonly Action<WordEntry> _onSaved;
    private readonly ObservableCollection<ExampleRow> _phrases;
    private readonly ObservableCollection<ExampleRow> _sentences;
    private bool _saved;

    private sealed class ExampleRow(TextPair pair)
    {
        public string Foreign { get; set; } = pair.Foreign;
        public string Translation { get; set; } = pair.Translation;
        public TextPair ToPair() => new(Foreign, Translation);
    }

    public WordEditorWindow(WordEntry entry, Func<WordEntry, WordEntry> save, Action<WordEntry> onSaved)
    {
        _original = entry;
        _save = save;
        _onSaved = onSaved;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Heading.Text = entry.Revision == 0 ? "Add a word" : "Edit word";
        Title = $"{Heading.Text} · Jarvis";
        LanguageBox.ItemsSource = Languages.Supported;
        LanguageBox.SelectedValue = entry.Language;
        WordBox.Text = entry.Word;
        TranslationBox.Text = entry.Translation;
        PronunciationBox.Text = entry.Pronunciation;
        AliasesBox.Text = string.Join(Environment.NewLine, entry.Aliases);
        DescriptionBox.Text = entry.Description.Foreign;
        TranslatedDescriptionBox.Text = entry.Description.Translation;
        PhraseList.ItemsSource = _phrases = new(entry.Phrases.Select(p => new ExampleRow(p)));
        SentenceList.ItemsSource = _sentences = new(entry.Sentences.Select(p => new ExampleRow(p)));
        Loaded += (_, _) =>
        {
            var first = entry.Word.Length > 0 && entry.Translation.Length == 0 ? TranslationBox : WordBox;
            first.Focus();
            first.SelectAll();
        };
    }

    public Guid EntryId => _original.Id;

    private WordEntry Draft() => _original with
    {
        Language = (string)LanguageBox.SelectedValue,
        Word = WordBox.Text,
        Translation = TranslationBox.Text,
        Pronunciation = PronunciationBox.Text,
        Aliases = AliasesBox.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        Description = new(DescriptionBox.Text, TranslatedDescriptionBox.Text),
        Phrases = _phrases.Select(p => p.ToPair()).ToArray(),
        Sentences = _sentences.Select(p => p.ToPair()).ToArray()
    };

    public bool IsDirty
    {
        get
        {
            var draft = Draft();
            // Records compare array references. Compare their elements separately.
            var fields = draft with { Aliases = _original.Aliases, Phrases = _original.Phrases, Sentences = _original.Sentences };
            return fields != _original || !draft.Aliases.SequenceEqual(_original.Aliases) ||
                   !draft.Phrases.SequenceEqual(_original.Phrases) || !draft.Sentences.SequenceEqual(_original.Sentences);
        }
    }

    private void AddExample(object sender, RoutedEventArgs e)
    {
        var list = (ItemsControl)((Button)sender).Tag;
        var rows = (ObservableCollection<ExampleRow>)list.ItemsSource;
        var row = new ExampleRow(new("", ""));
        rows.Add(row);
        Dispatcher.InvokeAsync(() =>
        {
            if (list.ItemContainerGenerator.ContainerFromItem(row) is not FrameworkElement container) return;
            container.BringIntoView();
            container.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }, DispatcherPriority.Loaded);
    }

    private void RemoveExample(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var rows = (ObservableCollection<ExampleRow>)button.Tag;
        rows.Remove((ExampleRow)button.DataContext);
    }

    private void Save()
    {
        WordEntry entry;
        try
        {
            entry = _save(Draft());
        }
        catch (Exception error)
        {
            Feedback.Text = error.Message;
            Feedback.Foreground = (Brush)FindResource("Danger");
            return;
        }

        _saved = true;
        Close();
        _onSaved(entry);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!_saved && !((App)Application.Current).IsExiting && IsDirty)
            e.Cancel = MessageBox.Show(this, "Discard your unsaved changes?", "Jarvis",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes;
    }

    private void EditorKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            Save();
        }
    }

    private void SaveClick(object sender, RoutedEventArgs e) => Save();
    private void CancelClick(object sender, RoutedEventArgs e) => Close();
}
