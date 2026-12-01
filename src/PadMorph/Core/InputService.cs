using System.Collections.Concurrent;
using Nefarius.ViGEm.Client;
using SDL;
using static SDL.SDL3;

namespace PadMorph.Core;

public enum PadFamily { Xbox, PlayStation, Nintendo, Generic }

/// <summary>A physical controller as the UI sees it.</summary>
public sealed record PadInfo(
    uint Id, string Guid, string Name, string TypeName, PadFamily Family,
    ushort Vendor, ushort Product, bool HasTouchpad, bool IsMapped, TargetLayout? MappedTo);

/// <summary>
/// Owns SDL and ViGEm on one dedicated thread. Reads physical pads and feeds the virtual ones.
/// When nothing is mapped it wakes 10 times per second; when mapping, at the chosen polling rate.
/// </summary>
public sealed unsafe class InputService : IDisposable
{
    private sealed class Mapping
    {
        public required SDL_Gamepad* Pad;
        public required VirtualPad Virtual;
        public required PadProfile Profile;
        public required bool HasTouchpad;
        public required uint Id;
    }

    private readonly ConcurrentQueue<Action> _commands = new();
    private readonly Dictionary<uint, Mapping> _mappings = new();
    /// <summary>SDL ids of virtual pads (ours or others): never offered as input.</summary>
    private readonly HashSet<uint> _virtualIds = new();
    private readonly HashSet<uint> _knownIds = new();
    private readonly Thread _thread;
    private volatile bool _running = true;
    private ViGEmClient? _vigem;
    private (VirtualKind kind, DateTime until)? _expectVirtual;
    private SDL_Gamepad* _previewPad;
    private uint _previewId;

    public int PollingHz { get; set; } = 500;
    public string? VigemError { get; private set; }
    public IReadOnlyList<PadInfo> Devices { get; private set; } = Array.Empty<PadInfo>();
    public event Action? DevicesChanged;
    public event Action<string>? Error;

    /// <summary>Live state of the selected pad, for the UI preview. Written by the input thread.</summary>
    public PadState Preview;
    public volatile bool PreviewEnabled;

    public InputService()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "PadMorph input", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Post(Action a) => _commands.Enqueue(a);

    public void StartMapping(string guid, PadProfile profile) => Post(() => DoStart(guid, profile));
    public void StopMapping(string guid) => Post(() => DoStop(guid));
    public void StopAll() => Post(() => { foreach (var id in _mappings.Keys.ToList()) DoStopId(id); Publish(); });
    public void SelectPreview(string? guid) => Post(() => DoSelectPreview(guid));

    private void Run()
    {
        try
        {
            SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1");
            if (!SDL_Init(SDL_InitFlags.SDL_INIT_GAMEPAD | SDL_InitFlags.SDL_INIT_EVENTS))
            {
                Error?.Invoke("No se pudo iniciar SDL: " + SDL_GetError());
                return;
            }
        }
        catch (Exception ex)
        {
            Error?.Invoke("No se pudo cargar SDL3: " + ex.Message);
            return;
        }

        try { _vigem = new ViGEmClient(); }
        catch (Exception ex) { VigemError = ex.Message; }

        using var timer = new HiResTimer();
        Refresh();
        SDL_Event ev;
        while (_running)
        {
            while (_commands.TryDequeue(out var cmd))
            {
                try { cmd(); } catch (Exception ex) { Error?.Invoke(ex.Message); }
            }

            bool changed = false;
            while (SDL_PollEvent(&ev))
            {
                var t = (SDL_EventType)ev.type;
                if (t == SDL_EventType.SDL_EVENT_GAMEPAD_ADDED || t == SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED)
                    changed = true;
            }
            if (changed) Refresh();

            if (_mappings.Count > 0)
            {
                foreach (var m in _mappings.Values)
                {
                    var s = Read(m.Pad);
                    if (m.Profile.NintendoLabels) s = s.SwapFaceButtons();
                    m.Virtual.Submit(s, m.HasTouchpad);
                    if (m.Id == _previewId) Preview = s;
                }
                if (PreviewEnabled && _previewPad != null && !_mappings.ContainsKey(_previewId))
                    Preview = Read(_previewPad);
                timer.Wait(1000.0 / Math.Clamp(PollingHz, 125, 1000));
            }
            else
            {
                if (PreviewEnabled && _previewPad != null)
                {
                    Preview = Read(_previewPad);
                    timer.Wait(16); // ~60 Hz is plenty for drawing
                }
                else timer.Wait(100);
            }
        }

        foreach (var id in _mappings.Keys.ToList()) DoStopId(id);
        if (_previewPad != null) SDL_CloseGamepad(_previewPad);
        _vigem?.Dispose();
        SDL_Quit();
    }

    private static PadState Read(SDL_Gamepad* p)
    {
        // SDL_PollEvent already updated the pads; reading the cached state is cheap.
        var s = new PadState();
        uint b = 0;
        for (int i = 0; i <= (int)PadButton.Touchpad; i++)
            if (SDL_GetGamepadButton(p, (SDL_GamepadButton)i)) b |= 1u << i;
        s.Buttons = b;
        s.LX = SDL_GetGamepadAxis(p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX);
        s.LY = SDL_GetGamepadAxis(p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY);
        s.RX = SDL_GetGamepadAxis(p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX);
        s.RY = SDL_GetGamepadAxis(p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY);
        s.LT = SDL_GetGamepadAxis(p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER);
        s.RT = SDL_GetGamepadAxis(p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER);
        return s;
    }

    private void Refresh()
    {
        int count;
        var ids = SDL_GetGamepads(&count);
        var now = new HashSet<uint>();
        if (ids != null)
        {
            for (int i = 0; i < count; i++) now.Add((uint)ids[i]);
            SDL_free(ids);
        }

        // New devices that appear right after we plug a virtual pad, with its type, are ours.
        foreach (var id in now)
        {
            if (_knownIds.Contains(id)) continue;
            if (_expectVirtual is { } e && DateTime.UtcNow < e.until && MatchesVirtual(id, e.kind))
            {
                _virtualIds.Add(id); // keep the window open: one virtual pad can show up as more than one SDL device
            }
            else if (LooksVirtual(id)) _virtualIds.Add(id);
        }
        _knownIds.Clear();
        _knownIds.UnionWith(now);
        _virtualIds.IntersectWith(now);

        // Pads that disappeared while mapped: drop the virtual pad too (avoids a "ghost" pad in games).
        foreach (var id in _mappings.Keys.ToList())
            if (!now.Contains(id)) DoStopId(id, keepHidden: true);
        if (_previewPad != null && !now.Contains(_previewId)) { SDL_CloseGamepad(_previewPad); _previewPad = null; }

        Publish(now);

        // Pads marked "map automatically" start as soon as they show up.
        foreach (var d in Devices)
        {
            if (d.IsMapped) continue;
            var prof = App.Settings.Profiles.Find(p => p.Guid == d.Guid && p.AutoStart);
            if (prof != null) DoStart(d.Guid, prof);
        }
    }

    private void Publish(HashSet<uint>? ids = null)
    {
        ids ??= new HashSet<uint>(_knownIds);
        var list = new List<PadInfo>();
        foreach (var id in ids)
        {
            if (_virtualIds.Contains(id)) continue;
            var jid = (SDL_JoystickID)id;
            var type = SDL_GetRealGamepadTypeForID(jid);
            var guid = GuidString(SDL_GetGamepadGUIDForID(jid));
            _mappings.TryGetValue(id, out var m);
            list.Add(new PadInfo(
                id, guid, SDL_GetGamepadNameForID(jid) ?? "Mando", TypeName(type), Family(type),
                SDL_GetGamepadVendorForID(jid), SDL_GetGamepadProductForID(jid),
                type is SDL_GamepadType.SDL_GAMEPAD_TYPE_PS4 or SDL_GamepadType.SDL_GAMEPAD_TYPE_PS5,
                m != null, m?.Profile.Layout));
        }
        Devices = list.OrderBy(d => d.Name).ToList();
        Log.Write($"Mandos: {Devices.Count} reales, {_virtualIds.Count} virtuales ignorados. "
            + string.Join(" | ", Devices.Select(d => $"{d.Name} [{d.TypeName}] {d.Vendor:X4}:{d.Product:X4} guid={d.Guid}{(d.IsMapped ? " -> " + d.MappedTo : "")}")));
        DevicesChanged?.Invoke();
    }

    private bool MatchesVirtual(uint id, VirtualKind kind)
    {
        var t = SDL_GetRealGamepadTypeForID((SDL_JoystickID)id);
        return kind == VirtualKind.Xbox360
            ? t is SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOX360 or SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOXONE or SDL_GamepadType.SDL_GAMEPAD_TYPE_STANDARD
            : t == SDL_GamepadType.SDL_GAMEPAD_TYPE_PS4;
    }

    /// <summary>Known virtual buses (Steam, Oculus, ViGEm from other apps).</summary>
    private static bool LooksVirtual(uint id)
    {
        var jid = (SDL_JoystickID)id;
        var name = SDL_GetGamepadNameForID(jid) ?? "";
        var path = SDL_GetGamepadPathForID(jid) ?? "";
        // "\\?\hid#vid_054c&pid_05c4#2&be03103&0&0000#{guid}" -> "hid\vid_054c&pid_05c4\2&be03103&0&0000"
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            var inst = path[4..];
            int g = inst.LastIndexOf("#{", StringComparison.Ordinal);
            if (g > 0) inst = inst[..g];
            if (HidHide.IsUnderViGEm(inst.Replace('#', '\\'))) return true;
        }
        return name.Contains("Steam Virtual", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Synthetic", StringComparison.OrdinalIgnoreCase)
            || path.Contains("vigem", StringComparison.OrdinalIgnoreCase)
            || path.Contains("oculus", StringComparison.OrdinalIgnoreCase);
    }

    private void DoStart(string guid, PadProfile profile)
    {
        var info = Devices.FirstOrDefault(d => d.Guid == guid);
        if (info == null) return;
        if (_vigem == null)
        {
            Error?.Invoke("Falta el driver ViGEmBus. Instálalo para crear el mando virtual.");
            return;
        }
        if (_mappings.ContainsKey(info.Id)) DoStopId(info.Id);

        var pad = SDL_OpenGamepad((SDL_JoystickID)info.Id);
        if (pad == null)
        {
            Error?.Invoke("No se pudo abrir el mando: " + SDL_GetError());
            return;
        }

        var kind = Layouts.Get(profile.Layout).Kind;
        _expectVirtual = (kind, DateTime.UtcNow.AddSeconds(4));
        VirtualPad vp;
        try { vp = new VirtualPad(_vigem, kind); }
        catch (Exception ex)
        {
            SDL_CloseGamepad(pad);
            Error?.Invoke("No se pudo crear el mando virtual: " + ex.Message);
            return;
        }

        var map = new Mapping { Pad = pad, Virtual = vp, Profile = profile, HasTouchpad = info.HasTouchpad, Id = info.Id };
        vp.Rumble += (low, high) => Post(() =>
        {
            if (_mappings.TryGetValue(map.Id, out var cur) && cur == map)
            {
                bool ok = SDL_RumbleGamepad(map.Pad, (ushort)(low * 257), (ushort)(high * 257), (low | high) == 0 ? 0u : 10_000u);
                Log.Write($"Vibración pedida por el juego: {low}/{high} -> mando real {(ok ? "ok" : "falló: " + SDL_GetError())}");
            }
        });
        _mappings[info.Id] = map;
        Log.Write($"Mapeo iniciado: {info.Name} -> {profile.Layout} ({kind})");

        if (App.Settings.HidePhysical) HidHide.HideAsync(info.Vendor, info.Product);
        Publish();
    }

    private void DoStop(string guid)
    {
        var info = Devices.FirstOrDefault(d => d.Guid == guid);
        if (info != null) DoStopId(info.Id);
        Publish();
    }

    private void DoStopId(uint id, bool keepHidden = false)
    {
        if (!_mappings.Remove(id, out var m)) return;
        Log.Write($"Mapeo detenido: {m.Profile.Name}");
        m.Virtual.Dispose();
        if (m.Pad != _previewPad) SDL_CloseGamepad(m.Pad);
        if (!keepHidden && _mappings.Count == 0) HidHide.RestoreAllAsync();
    }

    private void DoSelectPreview(string? guid)
    {
        var info = guid == null ? null : Devices.FirstOrDefault(d => d.Guid == guid);
        if (info?.Id == _previewId && _previewPad != null) return;
        if (_previewPad != null && !_mappings.ContainsKey(_previewId)) SDL_CloseGamepad(_previewPad);
        _previewPad = null;
        _previewId = 0;
        Preview = default;
        if (info == null) return;
        _previewId = info.Id;
        _previewPad = _mappings.TryGetValue(info.Id, out var m) ? m.Pad : SDL_OpenGamepad((SDL_JoystickID)info.Id);
    }

    private static string GuidString(SDL_GUID g)
    {
        byte* buf = stackalloc byte[33];
        SDL_GUIDToString(g, buf, 33);
        return new string((sbyte*)buf);
    }

    public static PadFamily Family(SDL_GamepadType t) => t switch
    {
        SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOX360 or SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOXONE => PadFamily.Xbox,
        SDL_GamepadType.SDL_GAMEPAD_TYPE_PS3 or SDL_GamepadType.SDL_GAMEPAD_TYPE_PS4 or SDL_GamepadType.SDL_GAMEPAD_TYPE_PS5 => PadFamily.PlayStation,
        SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_PRO or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_LEFT
            or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_RIGHT or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_PAIR
            or SDL_GamepadType.SDL_GAMEPAD_TYPE_GAMECUBE => PadFamily.Nintendo,
        _ => PadFamily.Generic,
    };

    public static string TypeName(SDL_GamepadType t) => t switch
    {
        SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOX360 => "Xbox 360",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOXONE => "Xbox One / Series",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_PS3 => "PlayStation 3",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_PS4 => "PlayStation 4",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_PS5 => "PlayStation 5",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_PRO => "Switch Pro",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_PAIR => "Joy-Con (pareja)",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_LEFT => "Joy-Con izquierdo",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_RIGHT => "Joy-Con derecho",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_GAMECUBE => "GameCube",
        SDL_GamepadType.SDL_GAMEPAD_TYPE_STEAM => "Steam",
        _ => "Mando genérico",
    };

    public void Dispose()
    {
        _running = false;
        _thread.Join(2000);
    }
}
