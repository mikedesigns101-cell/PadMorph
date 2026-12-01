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

    /// <summary>Removes PadMorph from HidHide's list of apps allowed to see hidden pads.</summary>
    public static void UnregisterApp()
    {
        if (CliPath == null) return;
        try { RunCli(new[] { "--app-unreg", Environment.ProcessPath! }); } catch { }
    }

    /// <summary>All HID instances of the device, including the other interfaces of the same container.</summary>
    internal static List<string> FindInstancePaths(ushort vendor, ushort product)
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
                if (inst.Contains(key, StringComparison.OrdinalIgnoreCase) || baseInst.Contains(key, StringComparison.OrdinalIgnoreCase)
                    || BluetoothMatch(inst, vendor, product))
                {
                    // Virtual 360 / DS4 pads use the same ids as real ones. Never hide them,
                    // or games would lose the virtual pad PadMorph just created.
                    if (IsUnderViGEm(inst)) continue;
                    found.Add(inst);
                }
            }
        }
        return found;
    }

    /// <summary>True if any parent of the device is driven by the ViGEmBus service.</summary>
    public static bool IsUnderViGEm(string instancePath)
    {
        if (CM_Locate_DevNodeW(out uint node, instancePath, 0) != 0) return false;
        var buf = new char[256];
        for (int depth = 0; depth < 8; depth++)
        {
            if (CM_Get_Parent(out uint parent, node, 0) != 0) return false;
            node = parent;
            uint len = (uint)(buf.Length * 2);
            if (CM_Get_DevNode_Registry_PropertyW(node, CM_DRP_SERVICE, out _, buf, ref len, 0) == 0)
            {
                var service = new string(buf, 0, Math.Max(0, (int)len / 2 - 1)).TrimEnd('\0');
                if (service.Equals("ViGEmBus", StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    private const uint CM_DRP_SERVICE = 0x00000005;
    [System.Runtime.InteropServices.DllImport("cfgmgr32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);
    [System.Runtime.InteropServices.DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint parent, uint devInst, uint flags);
    [System.Runtime.InteropServices.DllImport("cfgmgr32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(uint devInst, uint property, out uint regType,
        [System.Runtime.InteropServices.Out] char[] buffer, ref uint length, uint flags);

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
