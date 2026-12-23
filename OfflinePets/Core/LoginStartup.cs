using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OfflinePets.Core;

internal static class LoginStartup
{
    internal static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), "OfflinePets.lnk");

    internal static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static (string Target,string Directory) Read(string path)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic link = shell.CreateShortcut(path);
            try { return ((string)link.TargetPath, (string)link.WorkingDirectory); }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    internal static Version? FileVersion(string path)
    {
        var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
        if (v.FileVersion == null) return null;
        return new Version(v.FileMajorPart,v.FileMinorPart,v.FileBuildPart,v.FilePrivatePart);
    }

    internal static void CheckTarget()
    {
        try
        {
            string path = ShortcutPath;
            if (!File.Exists(path)) return;
            string current = Environment.ProcessPath!;
            var original = Read(path);
            string target = original.Target;
            if (string.IsNullOrWhiteSpace(target)) throw new InvalidDataException("바로가기 대상이 비어 있습니다.");
            if (SamePath(target,current)) return;
            string paths = $"\n\n자동 실행\n{target}\n\n현재 실행\n{current}";
            if (File.Exists(target))
            {
                var registered = FileVersion(target);
                var running = FileVersion(current);
                if (registered == null || running == null || registered > running)
                {
                    System.Windows.MessageBox.Show("자동 실행 파일이 더 최신이거나 버전을 확인할 수 없어 기존 경로를 유지합니다."+paths,"OfflinePets");
                    return;
                }
            }
            if (System.Windows.MessageBox.Show("Windows 로그인 시 실행할 파일을 현재 경로로 변경하시겠습니까?"+paths,
                "OfflinePets 자동 실행",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,
                System.Windows.MessageBoxResult.No) != System.Windows.MessageBoxResult.Yes) return;
            if (!File.Exists(path) || Read(path) != original)
                throw new IOException("확인 중 바로가기가 변경되었습니다.");
            Apply(true,path,current);
        }
        catch(Exception ex)
        {
            Diagnostics.Write("startup shortcut",ex);
            System.Windows.MessageBox.Show("자동 실행 바로가기를 확인해 주세요.\n"+ex.Message,"OfflinePets");
        }
    }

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
            var saved = Read(temporary);
            if (!SamePath(saved.Target,executable) || !SamePath(saved.Directory,Path.GetDirectoryName(executable)!))
                throw new IOException("자동 실행 바로가기 경로를 확인할 수 없습니다.");
            File.Move(temporary, shortcutPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
