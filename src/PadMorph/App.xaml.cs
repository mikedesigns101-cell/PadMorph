using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using PadMorph.Core;
using Forms = System.Windows.Forms;

namespace PadMorph;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();
    public static InputService Input { get; private set; } = null!;

    private Mutex? _single;
    private EventWaitHandle? _showSignal;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _window;
    private bool _toldAboutTray;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--uninstall"))
        {
            // Called by the uninstaller: give every hidden pad back and leave no trace in startup.
            Settings = AppSettings.Load();
            HidHide.RestoreAll();
            HidHide.UnregisterApp();
            WindowsStartup.Set(false);
            Log.Write("Desinstalación: mandos restaurados e inicio con Windows quitado.");
            Shutdown();
            return;
        }
        if (e.Args.Contains("--selftest")) { SelfTest(); return; }
        if (e.Args.Contains("--selftest-load")) { SelfTestLoad(); return; }
        int dry = Array.IndexOf(e.Args, "--hidhide-dry");
        if (dry >= 0 && dry + 2 < e.Args.Length)
        {
            var v = Convert.ToUInt16(e.Args[dry + 1], 16); var p = Convert.ToUInt16(e.Args[dry + 2], 16);
            var found = HidHide.FindInstancePaths(v, p);
            Log.Write($"hidhide-dry {v:X4}:{p:X4} -> {found.Count} rutas: {string.Join(" | ", found)}");
            Shutdown();
            return;
        }

        _single = new Mutex(true, "PadMorph.SingleInstance", out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "PadMorph.Show");
        if (!first)
        {
            _showSignal.Set(); // ask the running copy to show itself
            Shutdown();
            return;
        }

        Settings = AppSettings.Load();
        // Our own violet accent instead of the Windows one, so the app looks the same on every PC.
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(
            System.Windows.Media.Color.FromRgb(0x7C, 0x5C, 0xFF), Wpf.Ui.Appearance.ApplicationTheme.Dark);
        // A previous run that crashed may have left the physical pad hidden: give it back first.
        HidHide.RestoreAll();

        if (!Settings.FirstRunDone)
        {
            Settings.FirstRunDone = true;
            if (Settings.StartWithWindows) WindowsStartup.Set(true);
            Settings.Save();
        }
        else if (Settings.StartWithWindows && !WindowsStartup.IsEnabled)
        {
            WindowsStartup.Set(true); // the exe was moved: point the startup entry at the new place
        }

        AppDomain.CurrentDomain.UnhandledException += (_, _) => HidHide.RestoreAll();
        DispatcherUnhandledException += (_, a) =>
        {
            a.Handled = true;
            Notify("PadMorph", a.Exception.Message);
        };

        Input = new InputService { PollingHz = Settings.PollingHz };
        Input.Error += msg => Dispatcher.BeginInvoke(() => Notify("PadMorph", msg));
        HidHide.Status += Log.Write;
        Input.Error += Log.Write;
        Log.Write($"PadMorph {typeof(App).Assembly.GetName().Version} iniciado. Args: {string.Join(' ', e.Args)}");

        CreateTray();
        new Thread(() =>
        {
            while (_showSignal.WaitOne()) Dispatcher.BeginInvoke(ShowWindow);
        }) { IsBackground = true }.Start();

        if (!e.Args.Contains("--tray")) ShowWindow();
        else TrimMemory();

        // Developer aid: --snapshot <file.png> saves an image of the window (used for the README).
        int snap = Array.IndexOf(e.Args, "--snapshot");
        if (snap >= 0 && snap + 1 < e.Args.Length && _window != null)
        {
            var file = e.Args[snap + 1];
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            t.Tick += (_, _) => { t.Stop(); _window?.SaveSnapshot(file); };
            t.Start();
        }
    }

    private void CreateTray()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "PadMorph",
            Visible = true,
        };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir PadMorph", null, (_, _) => ShowWindow());
        menu.Items.Add("Detener todos los mapeos", null, (_, _) => Input.StopAll());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => Quit());
        _tray.ContextMenuStrip = menu;
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) ShowWindow(); };
    }

    public void ShowWindow()
    {
        if (_window == null)
        {
            _window = new MainWindow();
            _window.Closed += (_, _) =>
            {
                _window = null;
                if (!_toldAboutTray)
                {
                    _toldAboutTray = true;
                    Notify("PadMorph sigue activo", "Tus mandos siguen mapeados. Lo tienes en la bandeja, junto al reloj.");
                }
                TrimMemory();
            };
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void Notify(string title, string text) =>
        _tray?.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.None);

    public void Quit()
    {
        _window?.Close();
        Input.Dispose();
        HidHide.RestoreAll();
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        Shutdown();
    }

    /// <summary>
    /// Developer check of the output side: plugs a virtual Xbox 360 pad, holds A + left stick right +
    /// full right trigger for 4 seconds, then unplugs. Read it from outside with XInput.
    /// </summary>
    private void SelfTest()
    {
        using var client = new Nefarius.ViGEm.Client.ViGEmClient();
        using (var pad = new VirtualPad(client, VirtualKind.Xbox360))
        {
            var s = new PadState { Buttons = 1u << (int)PadButton.South, LX = 32767, RT = 32767 };
            pad.Submit(s, false);
            Thread.Sleep(4000);
        }
        Shutdown();
    }

    /// <summary>Load check: sweeps the left stick at 500 Hz for 20 s, the same rate PadMorph uses by default.</summary>
    private void SelfTestLoad()
    {
        using var client = new Nefarius.ViGEm.Client.ViGEmClient();
        using (var pad = new VirtualPad(client, VirtualKind.Xbox360))
        using (var timer = new HiResTimer())
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 20_000)
            {
                var s = new PadState { LX = (short)(Math.Sin(sw.ElapsedMilliseconds / 300.0) * 32000) };
                pad.Submit(s, false);
                timer.Wait(2);
            }
        }
        Shutdown();
    }

    /// <summary>With the window closed nothing is drawn; hand the unused memory back to Windows.</summary>
    private static void TrimMemory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1);
    }

    [DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr proc, nint min, nint max);
}
