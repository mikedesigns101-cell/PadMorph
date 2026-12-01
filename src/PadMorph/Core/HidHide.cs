using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace PadMorph.Core;

/// <summary>
/// Hides the physical pad from games (not from PadMorph) with Nefarius HidHide, so games only see
/// the virtual one. Everything PadMorph hides is written to settings, and restored on stop, on exit
/// and on next start, so a crash can never leave the user without a controller.
/// </summary>
public static class HidHide
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static string? CliPath
    {
        get
        {
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var p = Path.Combine(pf, "Nefarius Software Solutions", "HidHide", "x64", "HidHideCLI.exe");
            return File.Exists(p) ? p : null;
        }
    }

    public static bool Installed => CliPath != null;

    public static event Action<string>? Status;

    public static Task HideAsync(ushort vendor, ushort product) => Task.Run(async () =>
    {
        if (CliPath == null) return;
        await Gate.WaitAsync();
        try
        {
            var paths = FindInstancePaths(vendor, product);
            if (paths.Count == 0) { Status?.Invoke("HidHide no encontró el mando físico para ocultarlo."); return; }
            var exe = Environment.ProcessPath!;
            var args = new List<string> { "--app-reg", exe };
            foreach (var p in paths) { args.Add("--dev-hide"); args.Add(p); }
            args.Add("--cloak-on");
            var (code, _) = RunCli(args);
            if (code != 0) { Status?.Invoke("HidHide no pudo ocultar el mando (¿falta permiso de administrador?)."); return; }
            lock (App.Settings) foreach (var p in paths) if (!App.Settings.HiddenByUs.Contains(p)) App.Settings.HiddenByUs.Add(p);
            App.Settings.Save();
            Status?.Invoke("Mando físico oculto para los juegos.");
        }
        catch (Exception ex) { Status?.Invoke("HidHide: " + ex.Message); }
        finally { Gate.Release(); }
    });

    public static Task RestoreAllAsync() => Task.Run(RestoreAll);

    /// <summary>Synchronous, for exit paths.</summary>
    public static void RestoreAll()
    {
        if (CliPath == null) return;
        List<string> paths;
        lock (App.Settings) paths = App.Settings.HiddenByUs.ToList();
        if (paths.Count == 0) return;
        Gate.Wait();
        try
        {
            var args = new List<string>();
            foreach (var p in paths) { args.Add("--dev-unhide"); args.Add(p); }
            var (code, _) = RunCli(args);
            if (code == 0)
            {
                lock (App.Settings) App.Settings.HiddenByUs.Clear();
                App.Settings.Save();
            }
        }
        catch { }
        finally { Gate.Release(); }
    }

    /// <summary>All HID instances of the device, including the other interfaces of the same container.</summary>
    private static List<string> FindInstancePaths(ushort vendor, ushort product)
    {
        var (_, json) = RunCli(new[] { "--dev-all" });
        var key = $"VID_{vendor:X4}&PID_{product:X4}";
        var found = new List<string>();
        using var doc = JsonDocument.Parse(json);
        foreach (var group in doc.RootElement.EnumerateArray())
        {
            if (!group.TryGetProperty("devices", out var devs)) continue;
            foreach (var d in devs.EnumerateArray())
            {
                var inst = d.GetProperty("deviceInstancePath").GetString() ?? "";
                var baseInst = d.TryGetProperty("baseContainerDeviceInstancePath", out var b) ? b.GetString() ?? "" : "";
                // ViGEm virtual pads use the same ids as a real 360 / DS4 but a short serial ("USB\VID_045E&PID_028E\01").
                // Never hide those: games would lose the virtual pad PadMorph just created.
                if (System.Text.RegularExpressions.Regex.IsMatch(baseInst, @"^USB\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}\\\d{1,3}$",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    continue;
                if (inst.Contains(key, StringComparison.OrdinalIgnoreCase) || baseInst.Contains(key, StringComparison.OrdinalIgnoreCase)
                    || BluetoothMatch(inst, vendor, product))
                    found.Add(inst);
            }
        }
        return found;
    }

    // Bluetooth HID shows the ids as "VID&0002057E_PID&2009".
    private static bool BluetoothMatch(string inst, ushort v, ushort p) =>
        inst.Contains($"{v:X4}_PID&{p:X4}", StringComparison.OrdinalIgnoreCase);

    private static (int code, string output) RunCli(IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(CliPath!)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var outText = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit(10_000);
        return (p.ExitCode, outText);
    }
}
