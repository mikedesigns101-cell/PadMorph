using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PadMorph.Core;
using Wpf.Ui.Controls;

namespace PadMorph;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _vm = new();
    private readonly DispatcherTimer _preview;
    private static readonly Brush Idle = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    private static readonly Brush StickIdle = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
    private Brush _lit = Brushes.White;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;

        App.Input.DevicesChanged += OnDevicesChanged;
        _vm.SyncDevices(App.Input.Devices);
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.SelectedLayout)) ApplyLayoutLook(); };
        ApplyLayoutLook();
        UpdateDriverStatus();

        _preview = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _preview.Tick += (_, _) => DrawPreview();
        App.Input.PreviewEnabled = true;
        _preview.Start();

        StateChanged += (_, _) =>
        {
            // Minimized: stop drawing, nothing to see.
            bool show = WindowState != WindowState.Minimized;
            App.Input.PreviewEnabled = show;
            if (show) _preview.Start(); else _preview.Stop();
        };
        Closed += (_, _) =>
        {
            _preview.Stop();
            App.Input.PreviewEnabled = false;
            App.Input.DevicesChanged -= OnDevicesChanged;
            App.Input.SelectPreview(null);
        };
    }

    private void OnDevicesChanged() =>
        Dispatcher.BeginInvoke(() => { _vm.SyncDevices(App.Input.Devices); UpdateDriverStatus(); });

    private void UpdateDriverStatus()
    {
        bool vigem = _vm.VigemOk, hid = _vm.HidHideOk;
        VigemIcon.Symbol = vigem ? SymbolRegular.CheckmarkCircle24 : SymbolRegular.ErrorCircle24;
        VigemIcon.Foreground = (Brush)FindResource(vigem ? "PmGood" : "PmWarn");
        VigemText.Text = vigem ? "Driver ViGEmBus" : "Falta el driver ViGEmBus";
        VigemLink.Visibility = vigem ? Visibility.Collapsed : Visibility.Visible;
        HidIcon.Symbol = hid ? SymbolRegular.CheckmarkCircle24 : SymbolRegular.Warning24;
        HidIcon.Foreground = (Brush)FindResource(hid ? "PmGood" : "PmWarn");
        HidText.Text = hid ? "HidHide" : "Sin HidHide: los juegos verán dos mandos";
        HidLink.Visibility = hid ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyLayoutLook()
    {
        var l = _vm.SelectedLayout;
        if (l == null) return;
        _lit = l.Accent;
        bool ps = l.IsPlayStation;
        L1Text.Text = ps ? "L1" : "LB";
        R1Text.Text = ps ? "R1" : "RB";
    }

    private void DrawPreview()
    {
        var s = App.Input.Preview;
        Lit(FSouth, s.Has(PadButton.South));
        Lit(FEast, s.Has(PadButton.East));
        Lit(FWest, s.Has(PadButton.West));
        Lit(FNorth, s.Has(PadButton.North));
        Lit(DUp, s.Has(PadButton.DpadUp));
        Lit(DDown, s.Has(PadButton.DpadDown));
        Lit(DLeft, s.Has(PadButton.DpadLeft));
        Lit(DRight, s.Has(PadButton.DpadRight));
        Lit(L1, s.Has(PadButton.LeftShoulder));
        Lit(R1, s.Has(PadButton.RightShoulder));
        Lit(BBack, s.Has(PadButton.Back));
        Lit(BStart, s.Has(PadButton.Start));
        Lit(BGuide, s.Has(PadButton.Guide));
        Lit(LStick, s.Has(PadButton.LeftStick));
        Lit(RStick, s.Has(PadButton.RightStick));
        LTFill.Width = 108.0 * Math.Max(0, (int)s.LT) / 32767.0;
        RTFill.Width = 108.0 * Math.Max(0, (int)s.RT) / 32767.0;
        LTr.X = s.LX / 32768.0 * 20; LTr.Y = s.LY / 32768.0 * 20;
        RTr.X = s.RX / 32768.0 * 20; RTr.Y = s.RY / 32768.0 * 20;
    }

    private void Lit(Border b, bool on)
    {
        var target = on ? _lit : (b == LStick || b == RStick ? StickIdle : Idle);
        if (!ReferenceEquals(b.Background, target)) b.Background = target;
    }

    public void SaveSnapshot(string file)
    {
        var root = (FrameworkElement)Content;
        var dpi = VisualTreeHelper.GetDpi(this);
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x1C)), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        bmp.Render(bg);
        bmp.Render(root);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var fs = System.IO.File.Create(file);
        enc.Save(fs);
    }

    private void Pad_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is PadItem p) _vm.SelectedPad = p;
    }

    private void Layout_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is LayoutItem l) _vm.SelectLayout(l);
    }

    private void Map_Click(object sender, RoutedEventArgs e) => _vm.ToggleMapping();

    private void Vigem_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://github.com/nefarius/ViGEmBus/releases/latest") { UseShellExecute = true });

    private void HidHide_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://github.com/nefarius/HidHide/releases/latest") { UseShellExecute = true });
}
