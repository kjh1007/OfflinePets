using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OfflinePets.Core;

internal sealed record ReleaseUpdate(Version Version, Uri Url, string Digest, long Size)
{
    private const string Repo = "kjh1007/OfflinePets";
    private static readonly HttpClient Client = new();
    internal static Version Current => typeof(ReleaseUpdate).Assembly.GetName().Version!;

    static ReleaseUpdate() => Client.DefaultRequestHeaders.UserAgent.ParseAdd("OfflinePets/" + Current.ToString(3));

    internal static async Task<ReleaseUpdate?> CheckAsync(CancellationToken token)
    {
        using var response = await Client.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", token);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
        var release = json.RootElement;
        string tag = release.GetProperty("tag_name").GetString()!;
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) || version.Build < 0 || version.Revision >= 0)
            throw new InvalidDataException("배포 버전 형식을 확인할 수 없습니다.");
        if (version <= Current) return null;
        string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        string name = $"OfflinePets-win-{arch}.exe";
        var asset = release.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == name);
        if (asset.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException($"배포 파일이 없습니다: {name}");
        var url = new Uri($"https://github.com/{Repo}/releases/download/{tag}/{name}");
        string? digest = asset.GetProperty("digest").GetString();
        if (asset.GetProperty("browser_download_url").GetString() != url.AbsoluteUri ||
            digest?.Length != 71 || !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("배포 파일의 주소 또는 SHA-256을 확인할 수 없습니다.");
        return new(version, url, digest[7..], asset.GetProperty("size").GetInt64());
    }

    internal async Task InstallAsync(CancellationToken token)
    {
        string target = Environment.ProcessPath!;
        if (!Path.GetFileNameWithoutExtension(target).StartsWith("OfflinePets", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("배포 실행파일에서 업데이트를 실행하세요.");
        string staged = Path.Combine(Path.GetDirectoryName(target)!, $".OfflinePets-{Guid.NewGuid():N}.exe");
        bool handedOff = false;
        try
        {
            using var response = await Client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            await using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
            {
                await response.Content.CopyToAsync(file, token);
                file.Position = 0;
                if (file.Length != Size || !Convert.ToHexString(await SHA256.HashDataAsync(file, token)).Equals(Digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("다운로드 파일 검증에 실패했습니다.");
            }

            // Paths travel as environment values so shell quoting cannot change their meaning.
            const string replace = """
                $ErrorActionPreference='Stop'
                $target=$env:OFFLINEPETS_TARGET
                $stage=$env:OFFLINEPETS_STAGE
                $backup=$stage+'.bak'
                function Replace-WithRetry($source,$destination,$backupPath) {
                    $clock=[Diagnostics.Stopwatch]::StartNew()
                    while ($true) {
                        try {
                            [IO.File]::Replace($source,$destination,$backupPath)
                            return
                        } catch {
                            $errorCause=$_.Exception
                            while ($errorCause.InnerException) { $errorCause=$errorCause.InnerException }
                            $code=$errorCause.HResult -band 65535
                            if (($code -ne 32 -and $code -ne 33) -or
                                $clock.ElapsedMilliseconds -ge 30000 -or
                                ![IO.File]::Exists($source) -or ![IO.File]::Exists($destination) -or
                                ($backupPath -and [IO.File]::Exists($backupPath))) { throw }
                            Start-Sleep -Milliseconds 250
                        }
                    }
                }
                try {
                    $old=Get-Process -Id $env:OFFLINEPETS_PID -ErrorAction SilentlyContinue
                    if ($old -and !$old.WaitForExit(60000)) { throw 'OfflinePets 종료 대기 시간이 초과되었습니다.' }
                    Replace-WithRetry $stage $target $backup
                    try { [Diagnostics.Process]::Start($target) | Out-Null }
                    catch { Replace-WithRetry $backup $target ([NullString]::Value); throw }
                    [IO.File]::Delete($backup)
                } catch {
                    Add-Type -AssemblyName PresentationFramework
                    [Windows.MessageBox]::Show($_.Exception.Message,'OfflinePets 업데이트') | Out-Null
                } finally { [IO.File]::Delete($stage) }
                """;
            var helper = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            { UseShellExecute = false, CreateNoWindow = true };
            helper.ArgumentList.Add("-NoProfile");
            helper.ArgumentList.Add("-NonInteractive");
            helper.ArgumentList.Add("-Command");
            helper.ArgumentList.Add(replace);
            helper.Environment["OFFLINEPETS_PID"] = Environment.ProcessId.ToString();
            helper.Environment["OFFLINEPETS_TARGET"] = target;
            helper.Environment["OFFLINEPETS_STAGE"] = staged;
            using var process = Process.Start(helper) ?? throw new IOException("업데이트 도우미를 시작할 수 없습니다.");
            handedOff = true;
        }
        finally { if (!handedOff) File.Delete(staged); }
    }
}
