using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using CommandExecutor.Services;
using Jarvis.Core;
using Jarvis.Web;

namespace CommandExecutor;

public partial class App : Application
{
    public bool IsExiting { get; private set; }

    private JarvisServer? _server;
    private GlobalShortcut? _hotKey;
    private TrayIcon? _tray;
    private EventWaitHandle? _activation;
    private RegisteredWaitHandle? _activationListener;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var port = JarvisServer.GetPort(e.Args);
            _activation = new EventWaitHandle(false, EventResetMode.AutoReset,
                $@"Local\Jarvis.CommandExecutor.{port}", out var first);
            if (!first)
            {
                _activation.Set();
                Shutdown();
                return;
            }
            _server = await JarvisServer.StartAsync(e.Args);
            var palette = new CommandLineWindow(_server.Commands, Present);
            MainWindow = palette;
            _activationListener = ThreadPool.RegisterWaitForSingleObject(_activation,
                (_, _) => Dispatcher.InvokeAsync(palette.BringUp), null, Timeout.Infinite, false);
            _tray = new TrayIcon((ImageSource)FindResource("Corgi"), palette.BringUp, palette.Execute);

            string gesture = Environment.GetEnvironmentVariable("JARVIS_HOTKEY") ?? "Ctrl+Alt+J";
            try
            {
                _hotKey = new GlobalShortcut(palette, gesture, palette.BringUp);
                palette.Shortcut.Text = gesture;
            }
            catch (Exception error)
            {
                palette.ShowMessage($"Could not register {gesture}. {error.Message} " +
                    "Use the tray icon, or set JARVIS_HOTKEY to another shortcut and restart Jarvis.");
            }
            palette.BringUp();
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Could not start Jarvis", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void Present(CommandResult result)
    {
        switch (result)
        {
            case ReadWord read:
                foreach (var previous in Windows.OfType<InfoCardWindow>().Where(w => w.EntryId == read.Entry.Id).ToArray())
                    previous.Close();
                new InfoCardWindow(read.Entry, () => Present(new EditWord(read.Entry))).Show();
                break;

            case EditWord edit:
                var current = Windows.OfType<WordEditorWindow>().FirstOrDefault(w => w.EntryId == edit.Entry.Id);
                if (current != null)
                {
                    if (current.WindowState == WindowState.Minimized) current.WindowState = WindowState.Normal;
                    current.Activate();
                    return;
                }

                new WordEditorWindow(edit.Entry, _server!.Vocabulary.Save, saved => Present(new ReadWord(saved))).Show();
                break;

            case OpenPage page:
                Process.Start(new ProcessStartInfo(_server!.Url + page.Path) { UseShellExecute = true });
                break;

            case ExitJarvis:
                if (Windows.OfType<WordEditorWindow>().Any(w => w.IsDirty) &&
                    MessageBox.Show("Discard unsaved word edits and exit Jarvis?", "Jarvis",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                IsExiting = true;
                Shutdown();
                break;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _activationListener?.Unregister(null);
        _activation?.Dispose();
        _hotKey?.Dispose();
        _tray?.Dispose();
        if (_server != null)
            Task.Run(async () => await _server.DisposeAsync()).GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
