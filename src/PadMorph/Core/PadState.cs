namespace PadMorph.Core;

/// <summary>Standard buttons, same order as SDL3's SDL_GamepadButton (by position, not by label).</summary>
public enum PadButton
{
    South = 0, East, West, North,
    Back, Guide, Start,
    LeftStick, RightStick,
    LeftShoulder, RightShoulder,
    DpadUp, DpadDown, DpadLeft, DpadRight,
    Misc1,
    RightPaddle1, LeftPaddle1, RightPaddle2, LeftPaddle2,
    Touchpad,
}

/// <summary>Snapshot of a physical pad. Plain struct, no allocations per frame.</summary>
public struct PadState : IEquatable<PadState>
{
    public uint Buttons;
    /// <summary>-32768..32767, Y positive = down (SDL convention).</summary>
    public short LX, LY, RX, RY;
    /// <summary>0..32767</summary>
    public short LT, RT;

    public readonly bool Has(PadButton b) => (Buttons & (1u << (int)b)) != 0;

    public bool Equals(PadState o) =>
        Buttons == o.Buttons && LX == o.LX && LY == o.LY && RX == o.RX && RY == o.RY && LT == o.LT && RT == o.RT;

    public override bool Equals(object? obj) => obj is PadState p && Equals(p);
    public override int GetHashCode() => HashCode.Combine(Buttons, LX, LY, RX, RY, LT, RT);

    /// <summary>Swap A/B and X/Y, for Nintendo pads when the user wants to go by the printed letters.</summary>
    public readonly PadState SwapFaceButtons()
    {
        var s = this;
        uint b = Buttons;
        bool south = (b & 1u) != 0, east = (b & 2u) != 0, west = (b & 4u) != 0, north = (b & 8u) != 0;
        b &= ~0xFu;
        if (east) b |= 1u;
        if (south) b |= 2u;
        if (north) b |= 4u;
        if (west) b |= 8u;
        s.Buttons = b;
        return s;
    }
}
