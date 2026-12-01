using System.IO;
using System.Text.Json;

namespace PadMorph.Core;

/// <summary>What the user chose for one physical pad (by SDL GUID).</summary>
public sealed class PadProfile
{
    public string Guid { get; set; } = "";
    public string Name { get; set; } = "";
    public TargetLayout Layout { get; set; } = TargetLayout.XboxSeries;
    /// <summary>Nintendo pads: follow printed letters instead of position.</summary>
    public bool NintendoLabels { get; set; }
    /// <summary>Remap automatically whenever this pad connects.</summary>
    public bool AutoStart { get; set; }
}

public sealed class AppSettings
{
    public bool StartWithWindows { get; set; } = true;
    public bool HidePhysical { get; set; } = true;
    public int PollingHz { get; set; } = 500;
    public bool FirstRunDone { get; set; }
    public List<PadProfile> Profiles { get; set; } = new();
    /// <summary>Device instance paths PadMorph hid with HidHide, so they can always be restored.</summary>
    public List<string> HiddenByUs { get; set; } = new();

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PadMorph");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly object Gate = new();

    public PadProfile ProfileFor(string guid, string name)
    {
        lock (Gate)
        {
            var p = Profiles.Find(x => x.Guid == guid);
            if (p == null)
            {
                p = new PadProfile { Guid = guid, Name = name };
                Profiles.Add(p);
            }
            return p;
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* corrupt file: start clean */ }
        return new AppSettings();
    }

    public void Save()
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, true);
        }
    }
}
