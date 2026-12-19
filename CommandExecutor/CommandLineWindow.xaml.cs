using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Jarvis.Core;

namespace CommandExecutor;

public partial class CommandLineWindow : Window
{
    private readonly CommandRouter _commands;
    private readonly Action<CommandResult> _present;
    private bool _editChoice;

    public CommandLineWindow(CommandRouter commands, Action<CommandResult> present)
    {
        _commands = commands;
        _present = present;
        InitializeComponent();
    }

    public void BringUp()
    {
        WindowState = WindowState.Normal;
        Show();
        Activate();
        InputBox.Focus();
        InputBox.SelectAll();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (((App)Application.Current).IsExiting) return;
        e.Cancel = true;
        Hide();
    }

    public void Execute(string input)
    {
        try
        {
            switch (_commands.Execute(input))
            {
                case CommandMessage message:
                    ShowMessage(message.Message);
                    break;
                case ChooseWord choose:
                    _editChoice = choose.Edit;
                    ShowMessage("Which word did you mean?", choose.Matches);
                    break;
                case var result:
                    Complete(result);
                    break;
            }
        }
        catch (Exception error)
        {
            ShowMessage(error.Message);
        }
    }

    public void ShowMessage(string text, WordEntry[]? matches = null)
    {
        Choices.ItemsSource = matches;
        Message.Text = text;
        Feedback.Visibility = Visibility.Visible;
        BringUp();
    }

    private void Complete(CommandResult result)
    {
        Hide();
        InputBox.Clear();
        Feedback.Visibility = Visibility.Collapsed;
        _present(result);
    }

    private void ChoiceClick(object sender, RoutedEventArgs e)
    {
        var entry = (WordEntry)((Button)sender).DataContext;
        Complete(_editChoice ? new EditWord(entry) : new ReadWord(entry));
    }

    private void InputChanged(object sender, TextChangedEventArgs e) => Feedback.Visibility = Visibility.Collapsed;

    private void FillCommand(object sender, RoutedEventArgs e)
    {
        InputBox.Text = (string)((Button)sender).Tag;
        InputBox.Focus();
        InputBox.CaretIndex = InputBox.Text.Length;
    }

    private void RunClick(object sender, RoutedEventArgs e) => Execute(InputBox.Text);
    private void ShortcutClick(object sender, RoutedEventArgs e) => Execute((string)((Button)sender).Tag);
    private void HideClick(object sender, RoutedEventArgs e) => Hide();
    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (IsVisible && !((App)Application.Current).IsExiting) Hide();
    }

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape || e.SystemKey == Key.F4 && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            e.Handled = true;
            Hide();
        }
    }
}
