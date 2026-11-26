using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OfflinePets.Core;

internal static class LoginStartup
{
    internal static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), "OfflinePets.lnk");

    internal static void Apply(bool enabled, string shortcutPath, string executable)
    {
        if (!enabled)
        {
            if (File.Exists(shortcutPath)) File.Delete(shortcutPath);
            return;
        }

        if (!File.Exists(executable)) throw new FileNotFoundException("자동 실행할 OfflinePets.exe를 찾을 수 없습니다.", executable);
        string directory = Path.GetDirectoryName(shortcutPath)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".OfflinePets-{Guid.NewGuid():N}.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic link = shell.CreateShortcut(temporary);
            try
            {
                link.TargetPath = executable;
                link.WorkingDirectory = Path.GetDirectoryName(executable);
                link.Description = "OfflinePets";
                link.Save();
            }
            finally { Marshal.FinalReleaseComObject(link); }
            File.Move(temporary, shortcutPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
