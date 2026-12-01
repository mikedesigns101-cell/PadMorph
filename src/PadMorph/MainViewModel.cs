using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using PadMorph.Core;

namespace PadMorph;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? n = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(n);
        return true;
    }
}

public sealed class PadItem : Observable
{
    private PadInfo _info;
    private bool _selected;
    public PadItem(PadInfo info) => _info = info;

    public PadInfo Info { get => _info; set { _info = value; Raise(""); } }
    public string Name => Info.Name;
    public string TypeName => Info.TypeName;
    public string Initial => Info.Family switch
    {
        PadFamily.Xbox => "X",
        PadFamily.PlayStation => "PS",
        PadFamily.Nintendo => "N",
        _ => "G",
    };
    public Brush FamilyBrush => new SolidColorBrush(Info.Family switch
    {
        PadFamily.Xbox => Color.FromRgb(0x10, 0x7C, 0x10),
        PadFamily.PlayStation => Color.FromRgb(0x2E, 0x5B, 0xC9),
        PadFamily.Nintendo => Color.FromRgb(0xE6, 0x00, 0x12),
        _ => Color.FromRgb(0x55, 0x5B, 0x6E),
    });
    public bool IsMapped => Info.IsMapped;
    public string Status => Info.IsMapped && Info.MappedTo is { } l ? "Activo → " + Layouts.Get(l).Name : "Sin mapear";
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
}

public sealed class LayoutItem : Observable
{
    private bool _selected;
    public LayoutItem(LayoutInfo info) => Info = info;
    public LayoutInfo Info { get; }
    public string Name => Info.Name;
    public string Subtitle => Info.Subtitle;
    public string South => Info.South;
    public string East => Info.East;
    public string West => Info.West;
    public string North => Info.North;
    public bool IsPlayStation => Info.Kind == VirtualKind.DualShock4;
    public Brush Accent => new SolidColorBrush((Color)ColorConverter.ConvertFromString(Info.Accent));
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
}

public sealed class MainViewModel : Observable
{
    public ObservableCollection<PadItem> Pads { get; } = new();
    public ObservableCollection<LayoutItem> LayoutsList { get; } =
        new(Layouts.All.Select(l => new LayoutItem(l)));

    private PadItem? _selectedPad;
    private LayoutItem? _selectedLayout;

    public PadItem? SelectedPad
    {
        get => _selectedPad;
        set
        {
            if (_selectedPad != null) _selectedPad.IsSelected = false;
            if (!Set(ref _selectedPad, value)) return;
            if (value != null)
            {
                value.IsSelected = true;
                var prof = Profile!;
                SelectLayout(LayoutsList.First(l => l.Info.Layout == prof.Layout));
            }
            App.Input.SelectPreview(value?.Info.Guid);
            RaiseAll();
        }
    }

    public LayoutItem? SelectedLayout => _selectedLayout;

    public PadProfile? Profile => SelectedPad == null ? null : App.Settings.ProfileFor(SelectedPad.Info.Guid, SelectedPad.Name);

    public bool HasPad => SelectedPad != null;
    public bool NoPads => Pads.Count == 0;
    public bool IsMapped => SelectedPad?.IsMapped == true;
    public bool IsNintendo => SelectedPad?.Info.Family == PadFamily.Nintendo;
    public string Detected => SelectedPad == null ? "" : $"Detectado: {SelectedPad.TypeName}";
    public string ActionText => IsMapped ? "Detener mapeo" : "Mapear con un clic";
    public string KindNote => _selectedLayout == null ? "" : Layouts.KindNote(_selectedLayout.Info.Kind)
        + (_selectedLayout.Info.Layout is TargetLayout.PS5 or TargetLayout.PS3 or TargetLayout.PS2
            ? " Windows no tiene un driver para emular este modelo exacto: los juegos lo verán como un DualShock 4, con los mismos botones."
            : "");

    public bool AutoStart
    {
        get => Profile?.AutoStart == true;
        set { if (Profile is { } p) { p.AutoStart = value; App.Settings.Save(); Raise(); } }
    }

    public bool NintendoLabels
    {
        get => Profile?.NintendoLabels == true;
        set
        {
            if (Profile is not { } p) return;
            p.NintendoLabels = value;
            App.Settings.Save();
            Raise();
            if (IsMapped) App.Input.StartMapping(SelectedPad!.Info.Guid, p);
        }
    }

    public bool StartWithWindows
    {
        get => WindowsStartup.IsEnabled;
        set { WindowsStartup.Set(value); App.Settings.StartWithWindows = value; App.Settings.Save(); Raise(); }
    }

    public bool HidePhysical
    {
        get => App.Settings.HidePhysical;
        set
        {
            App.Settings.HidePhysical = value;
            App.Settings.Save();
            Raise();
            Raise(nameof(XInputWarning));
            if (!value) HidHide.RestoreAllAsync();
        }
    }

    public int[] Rates { get; } = { 250, 500, 1000 };
    public int PollingHz
    {
        get => App.Settings.PollingHz;
        set { App.Settings.PollingHz = value; App.Input.PollingHz = value; App.Settings.Save(); Raise(); }
    }

    /// <summary>XInput pads (Xbox) cannot be hidden by HidHide: say so instead of pretending.</summary>
    public bool XInputWarning => SelectedPad?.Info.Family == PadFamily.Xbox && App.Settings.HidePhysical;

    public bool VigemOk => App.Input.VigemError == null;
    public bool HidHideOk => HidHide.Installed;

    public void SelectLayout(LayoutItem item)
    {
        if (_selectedLayout != null) _selectedLayout.IsSelected = false;
        _selectedLayout = item;
        item.IsSelected = true;
        if (Profile is { } p && p.Layout != item.Info.Layout)
        {
            p.Layout = item.Info.Layout;
            App.Settings.Save();
            if (IsMapped) App.Input.StartMapping(SelectedPad!.Info.Guid, p); // switch live
        }
        Raise(nameof(SelectedLayout));
        Raise(nameof(KindNote));
    }

    public void ToggleMapping()
    {
        if (SelectedPad == null || Profile is not { } p) return;
        if (IsMapped)
        {
            p.AutoStart = false; // stopping by hand means "don't come back on reconnect"
            App.Input.StopMapping(SelectedPad.Info.Guid);
        }
        else
        {
            p.AutoStart = true; // one click = mapped now and every time it connects
            App.Input.StartMapping(SelectedPad.Info.Guid, p);
        }
        App.Settings.Save();
        Raise(nameof(AutoStart));
    }

    /// <summary>Called on the UI thread when the device list changes.</summary>
    public void SyncDevices(IReadOnlyList<PadInfo> devices)
    {
        var keepGuid = SelectedPad?.Info.Guid;
        foreach (var old in Pads.Where(p => devices.All(d => d.Guid != p.Info.Guid)).ToList()) Pads.Remove(old);
        foreach (var d in devices)
        {
            var existing = Pads.FirstOrDefault(p => p.Info.Guid == d.Guid);
            if (existing != null) existing.Info = d;
            else Pads.Add(new PadItem(d));
        }
        var sel = Pads.FirstOrDefault(p => p.Info.Guid == keepGuid) ?? Pads.FirstOrDefault();
        if (sel != _selectedPad) SelectedPad = sel;
        else RaiseAll();
    }

    private void RaiseAll()
    {
        foreach (var n in new[] { nameof(HasPad), nameof(NoPads), nameof(IsMapped), nameof(IsNintendo), nameof(Detected),
                     nameof(ActionText), nameof(AutoStart), nameof(NintendoLabels), nameof(VigemOk), nameof(HidHideOk), nameof(KindNote), nameof(XInputWarning) })
            Raise(n);
    }
}
