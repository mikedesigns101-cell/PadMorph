namespace PadMorph.Core;

/// <summary>Layout the user wants games to see.</summary>
public enum TargetLayout
{
    Xbox360,
    XboxSeries,
    PS5,
    PS4,
    PS3,
    PS2,
}

/// <summary>Real virtual device that ViGEmBus can create. Only these two exist.</summary>
public enum VirtualKind
{
    Xbox360,
    DualShock4,
}

public sealed record LayoutInfo(
    TargetLayout Layout,
    string Name,
    string Subtitle,
    VirtualKind Kind,
    string South, string East, string West, string North,
    string Accent);

public static class Layouts
{
    public static readonly LayoutInfo[] All =
    {
        new(TargetLayout.XboxSeries, "Xbox Series", "Xbox One / Series X|S", VirtualKind.Xbox360, "A", "B", "X", "Y", "#107C10"),
        new(TargetLayout.Xbox360,    "Xbox 360",    "Mando clásico de Xbox", VirtualKind.Xbox360, "A", "B", "X", "Y", "#5DC21E"),
        new(TargetLayout.PS5,        "PlayStation 5", "DualSense",           VirtualKind.DualShock4, "✕", "○", "□", "△", "#3B6FE0"),
        new(TargetLayout.PS4,        "PlayStation 4", "DualShock 4",         VirtualKind.DualShock4, "✕", "○", "□", "△", "#2E5BC9"),
        new(TargetLayout.PS3,        "PlayStation 3", "DualShock 3",         VirtualKind.DualShock4, "✕", "○", "□", "△", "#5B6B86"),
        new(TargetLayout.PS2,        "PlayStation 2", "DualShock 2",         VirtualKind.DualShock4, "✕", "○", "□", "△", "#44506A"),
    };

    public static LayoutInfo Get(TargetLayout l) => Array.Find(All, x => x.Layout == l)!;

    public static string KindNote(VirtualKind k) => k == VirtualKind.Xbox360
        ? "Los juegos verán un mando de Xbox (XInput)."
        : "Los juegos verán un mando de PlayStation (DualShock 4).";
}
