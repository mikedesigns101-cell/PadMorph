using System.IO;

namespace PadMorph.Core;

/// <summary>Small text log in %APPDATA%\PadMorph\padmorph.log, to help when something does not work.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(AppSettings.Folder, "padmorph.log");

    public static void Write(string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppSettings.Folder);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 256 * 1024) fi.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
