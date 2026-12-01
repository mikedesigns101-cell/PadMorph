using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace PadMorph.Core;

/// <summary>The virtual controller games see, created through ViGEmBus.</summary>
public sealed class VirtualPad : IDisposable
{
    private readonly IXbox360Controller? _x360;
    private readonly IDualShock4Controller? _ds4;
    private PadState _last;
    private bool _first = true;

    public VirtualKind Kind { get; }

    /// <summary>Rumble asked by the game: (low frequency, high frequency), 0..255.</summary>
    public event Action<byte, byte>? Rumble;

    public VirtualPad(ViGEmClient client, VirtualKind kind)
    {
        Kind = kind;
        if (kind == VirtualKind.Xbox360)
        {
            _x360 = client.CreateXbox360Controller();
            _x360.AutoSubmitReport = false;
            _x360.FeedbackReceived += (_, e) => Rumble?.Invoke(e.LargeMotor, e.SmallMotor);
            ConnectSafely(_x360.Connect, _x360.Disconnect);
        }
        else
        {
            _ds4 = client.CreateDualShock4Controller();
            _ds4.AutoSubmitReport = false;
#pragma warning disable CS0618 // still the simplest way to get rumble
            _ds4.FeedbackReceived += (_, e) => Rumble?.Invoke(e.LargeMotor, e.SmallMotor);
            ConnectSafely(_ds4.Connect, _ds4.Disconnect);
        }
    }

    /// <summary>
    /// The first plug after boot sometimes reports an error even though the device did appear.
    /// Unplug whatever half-exists and retry, so no orphan pad is left behind.
    /// </summary>
    private static void ConnectSafely(Action connect, Action disconnect)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { connect(); return; }
            catch (Exception ex)
            {
                Log.Write($"ViGEm Connect intento {attempt} falló: {ex.GetType().Name} {ex.Message}");
                try { disconnect(); } catch { }
                if (attempt >= 3) throw;
                Thread.Sleep(300);
            }
        }
    }

    /// <summary>Sends the state only when it changed. Returns true if something was sent.</summary>
    public bool Submit(in PadState s, bool hasTouchpad)
    {
        if (!_first && s.Equals(_last)) return false;
        _first = false;
        _last = s;
        if (_x360 != null) SubmitX360(_x360, s);
        else SubmitDs4(_ds4!, s, hasTouchpad);
        return true;
    }

    private static void SubmitX360(IXbox360Controller c, in PadState s)
    {
        c.SetButtonState(Xbox360Button.A, s.Has(PadButton.South));
        c.SetButtonState(Xbox360Button.B, s.Has(PadButton.East));
        c.SetButtonState(Xbox360Button.X, s.Has(PadButton.West));
        c.SetButtonState(Xbox360Button.Y, s.Has(PadButton.North));
        c.SetButtonState(Xbox360Button.Back, s.Has(PadButton.Back) || s.Has(PadButton.Touchpad));
        c.SetButtonState(Xbox360Button.Start, s.Has(PadButton.Start));
        c.SetButtonState(Xbox360Button.Guide, s.Has(PadButton.Guide));
        c.SetButtonState(Xbox360Button.LeftThumb, s.Has(PadButton.LeftStick));
        c.SetButtonState(Xbox360Button.RightThumb, s.Has(PadButton.RightStick));
        c.SetButtonState(Xbox360Button.LeftShoulder, s.Has(PadButton.LeftShoulder));
        c.SetButtonState(Xbox360Button.RightShoulder, s.Has(PadButton.RightShoulder));
        c.SetButtonState(Xbox360Button.Up, s.Has(PadButton.DpadUp));
        c.SetButtonState(Xbox360Button.Down, s.Has(PadButton.DpadDown));
        c.SetButtonState(Xbox360Button.Left, s.Has(PadButton.DpadLeft));
        c.SetButtonState(Xbox360Button.Right, s.Has(PadButton.DpadRight));
        c.SetAxisValue(Xbox360Axis.LeftThumbX, s.LX);
        c.SetAxisValue(Xbox360Axis.LeftThumbY, InvertY(s.LY));
        c.SetAxisValue(Xbox360Axis.RightThumbX, s.RX);
        c.SetAxisValue(Xbox360Axis.RightThumbY, InvertY(s.RY));
        c.SetSliderValue(Xbox360Slider.LeftTrigger, TriggerByte(s.LT));
        c.SetSliderValue(Xbox360Slider.RightTrigger, TriggerByte(s.RT));
        c.SubmitReport();
    }

    private static void SubmitDs4(IDualShock4Controller c, in PadState s, bool hasTouchpad)
    {
        c.SetButtonState(DualShock4Button.Cross, s.Has(PadButton.South));
        c.SetButtonState(DualShock4Button.Circle, s.Has(PadButton.East));
        c.SetButtonState(DualShock4Button.Square, s.Has(PadButton.West));
        c.SetButtonState(DualShock4Button.Triangle, s.Has(PadButton.North));
        c.SetButtonState(DualShock4Button.Share, s.Has(PadButton.Back));
        c.SetButtonState(DualShock4Button.Options, s.Has(PadButton.Start));
        c.SetButtonState(DualShock4Button.ThumbLeft, s.Has(PadButton.LeftStick));
        c.SetButtonState(DualShock4Button.ThumbRight, s.Has(PadButton.RightStick));
        c.SetButtonState(DualShock4Button.ShoulderLeft, s.Has(PadButton.LeftShoulder));
        c.SetButtonState(DualShock4Button.ShoulderRight, s.Has(PadButton.RightShoulder));
        byte lt = TriggerByte(s.LT), rt = TriggerByte(s.RT);
        c.SetButtonState(DualShock4Button.TriggerLeft, lt > 30);
        c.SetButtonState(DualShock4Button.TriggerRight, rt > 30);
        c.SetSliderValue(DualShock4Slider.LeftTrigger, lt);
        c.SetSliderValue(DualShock4Slider.RightTrigger, rt);
        c.SetButtonState(DualShock4SpecialButton.Ps, s.Has(PadButton.Guide));
        // Pads without a touchpad (Xbox, Switch) press it with their extra button (Share / Capture).
        bool touch = s.Has(PadButton.Touchpad) || (!hasTouchpad && s.Has(PadButton.Misc1));
        c.SetButtonState(DualShock4SpecialButton.Touchpad, touch);
        c.SetDPadDirection(Dpad(s));
        c.SetAxisValue(DualShock4Axis.LeftThumbX, AxisByte(s.LX));
        c.SetAxisValue(DualShock4Axis.LeftThumbY, AxisByte(s.LY));
        c.SetAxisValue(DualShock4Axis.RightThumbX, AxisByte(s.RX));
        c.SetAxisValue(DualShock4Axis.RightThumbY, AxisByte(s.RY));
        c.SubmitReport();
    }

    private static DualShock4DPadDirection Dpad(in PadState s)
    {
        bool u = s.Has(PadButton.DpadUp), d = s.Has(PadButton.DpadDown), l = s.Has(PadButton.DpadLeft), r = s.Has(PadButton.DpadRight);
        if (u && l) return DualShock4DPadDirection.Northwest;
        if (u && r) return DualShock4DPadDirection.Northeast;
        if (d && l) return DualShock4DPadDirection.Southwest;
        if (d && r) return DualShock4DPadDirection.Southeast;
        if (u) return DualShock4DPadDirection.North;
        if (d) return DualShock4DPadDirection.South;
        if (l) return DualShock4DPadDirection.West;
        if (r) return DualShock4DPadDirection.East;
        return DualShock4DPadDirection.None;
    }

    private static short InvertY(short v) => v == short.MinValue ? short.MaxValue : (short)-v;
    private static byte TriggerByte(short v) => (byte)(Math.Clamp((int)v, 0, 32767) * 255 / 32767);
    private static byte AxisByte(short v) => (byte)((v + 32768) >> 8);

    public void Dispose()
    {
        try { _x360?.Disconnect(); } catch { }
        try { _ds4?.Disconnect(); } catch { }
    }
}
