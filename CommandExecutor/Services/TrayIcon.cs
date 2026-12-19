using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CommandExecutor.Services;

internal sealed class TrayIcon : IDisposable
{
    private readonly ContextMenuStrip _menu = new();
    private readonly NotifyIcon _tray;

    public TrayIcon(ImageSource image, Action show, Action<string> execute)
    {
        _menu.Items.Add("Open commands", null, (_, _) => show());
        _menu.Items.Add("Word library", null, (_, _) => execute("library"));
        _menu.Items.Add("Review", null, (_, _) => execute("review"));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Exit Jarvis", null, (_, _) => execute("exit"));

        _tray = new NotifyIcon
        {
            Icon = CreateIcon(image),
            Text = "Jarvis • Open commands",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left) show();
        };
    }

    // Render the WPF vector once for the Windows notification area.
    private static Icon CreateIcon(ImageSource image)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
            drawing.DrawImage(image, new Rect(0, 2, 32, 28));
        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        png.Save(stream);
        stream.Position = 0;
        using var decoded = new Bitmap(stream);
        var handle = decoded.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);

    public void Dispose()
    {
        _tray.Visible = false;
        _tray.Icon?.Dispose();
        _tray.Dispose();
        _menu.Dispose();
    }
}
