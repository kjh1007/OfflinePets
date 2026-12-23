using System;
using System.IO;

namespace OfflinePets.Core;

internal static class Diagnostics
{
    private static readonly object Gate = new();
    internal static void Write(string context, Exception error)
    {
        try
        {
            lock (Gate)
            {
                string dir = Path.Combine(Settings.Root, "Logs");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "OfflinePets.log");
                if (File.Exists(path) && new FileInfo(path).Length >= 1024 * 1024)
                    File.Move(path, path + ".1", true);
                File.AppendAllText(path, $"{DateTimeOffset.Now:O} v{ReleaseUpdate.Current} {context}\n{error}\n");
            }
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
    }
}
