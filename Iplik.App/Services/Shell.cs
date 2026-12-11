using System.IO.Pipes;
using System.Text;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Iplik.App.Services;

/// <summary>
/// Tek örnek: ilk örnek adlandırılmış kanalı dinler; ikinci çalıştırma "göster" iletisi gönderip çıkar.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();

    private SingleInstance(Mutex mutex, string pipeName)
    {
        _mutex = mutex;
        _pipeName = pipeName;
    }

    /// <summary>İlk örneksek nesneyi döndürür; değilsek ilk örneğe "göster" gönderip null döner.</summary>
    public static SingleInstance? TryAcquire(string id)
    {
        // string.GetHashCode süreçten sürece değişir; kararlı bir özet kullan.
        string user = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName)))[..12];
        var mutex = new Mutex(initiallyOwned: true, $"Local\\{id}-{user}", out bool created);
        string pipe = $"{id}-{user}";
        if (created)
        {
            return new SingleInstance(mutex, pipe);
        }

        mutex.Dispose();
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
            client.Connect(2000);
            client.Write(Encoding.UTF8.GetBytes("goster"));
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            // İlk örnek yanıt vermiyorsa sessizce çık.
        }

        return null;
    }

    /// <summary>Başka bir çalıştırma "göster" istediğinde çağrılır (arka plan iş parçacığında).</summary>
    public void Listen(Action onShowRequested) => Task.Run(async () =>
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_cts.Token);
                var buffer = new byte[32];
                int n = await server.ReadAsync(buffer, _cts.Token);
                if (Encoding.UTF8.GetString(buffer, 0, n) == "goster")
                {
                    onShowRequested();
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException ex)
            {
                ErrorLog.Write("tek örnek kanalı", ex);
            }
        }
    });

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }

        _mutex.Dispose();
        _cts.Dispose();
    }
}

/// <summary>Sistem tepsisi simgesi ve menüsü.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon _image;

    public TrayIcon(Action open, Action exit, IEnumerable<(string Text, Action Action)>? extra = null)
    {
        _image = AppIcon.Create(32);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Aç", null, (_, _) => open());
        if (extra is not null)
        {
            foreach (var (text, action) in extra)
            {
                menu.Items.Add(text, null, (_, _) => action());
            }
        }

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => exit());
        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "İplik",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                open();
            }
        };
    }

    public void ShowInfo(string title, string text) => _icon.ShowBalloonTip(3000, title, text, Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }
}

/// <summary>
/// İplik'in özgün simgesi koddan çizilir: koyu mürekkep mavisi zemin üzerinde bir makara ve ondan çıkan iplik.
/// </summary>
public static class AppIcon
{
    public static Drawing.Icon Create(int size)
    {
        using var bmp = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Drawing.Color.Transparent);
            float s = size;
            using var bg = new Drawing.SolidBrush(Drawing.Color.FromArgb(255, 31, 58, 95));
            g.FillEllipse(bg, s * 0.04f, s * 0.04f, s * 0.92f, s * 0.92f);
            using var spool = new Drawing.SolidBrush(Drawing.Color.FromArgb(255, 242, 201, 76));
            g.FillRectangle(spool, s * 0.30f, s * 0.26f, s * 0.40f, s * 0.48f);
            using var rim = new Drawing.SolidBrush(Drawing.Color.FromArgb(255, 236, 240, 245));
            g.FillRectangle(rim, s * 0.24f, s * 0.20f, s * 0.52f, s * 0.08f);
            g.FillRectangle(rim, s * 0.24f, s * 0.72f, s * 0.52f, s * 0.08f);
            using var thread = new Drawing.Pen(Drawing.Color.FromArgb(255, 242, 201, 76), Math.Max(1.5f, s * 0.06f));
            g.DrawBezier(thread, s * 0.70f, s * 0.50f, s * 0.95f, s * 0.55f, s * 0.75f, s * 0.95f, s * 0.95f, s * 0.92f);
        }

        IntPtr h = bmp.GetHicon();
        using var temp = Drawing.Icon.FromHandle(h);
        var icon = (Drawing.Icon)temp.Clone();
        DestroyIcon(h);
        return icon;
    }

    public static System.Windows.Media.ImageSource CreateImageSource(int size)
    {
        using var icon = Create(size);
        var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle, System.Windows.Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        source.Freeze();
        return source;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
