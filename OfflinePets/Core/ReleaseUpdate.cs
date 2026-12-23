using System;
using System.Diagnostics;
using System.Collections.Generic;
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
    internal string LatestNotes { get; init; } = "";
    internal static string ReadLocalHistory()
    {
        using var stream=typeof(ReleaseUpdate).Assembly.GetManifestResourceStream("OfflinePets.CHANGELOG.md")
            ?? throw new InvalidDataException("업데이트 내역 리소스가 없습니다.");
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd();
    }
    internal static bool TryReleaseVersion(string? tag,out Version version)
    {
        version=new Version(0,0,0);
        if(tag==null || !tag.StartsWith('v') || !Version.TryParse(tag[1..],out var parsed) || parsed.Build<0 || parsed.Revision>=0)return false;
        version=parsed;return true;
    }
    internal async Task<string> ReadRemoteHistoryAsync(CancellationToken token)
    {
        var notes=new SortedDictionary<Version,string> { [Version]=LatestNotes };
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        bool complete=false;
        try
        {
            for(int page=1;page<=20;page++)
            {
                using var response=await Client.GetAsync($"https://api.github.com/repos/{Repo}/releases?per_page=100&page={page}",timeout.Token);
                response.EnsureSuccessStatusCode();
                using var doc=JsonDocument.Parse(await response.Content.ReadAsStreamAsync(timeout.Token));
                var entries=doc.RootElement;
                foreach(var item in entries.EnumerateArray())
                {
                    if(item.GetProperty("draft").GetBoolean() || item.GetProperty("prerelease").GetBoolean())continue;
                    if(!TryReleaseVersion(item.GetProperty("tag_name").GetString(),out var v) || v<=Current || v>Version)continue;
                    notes[v]=item.TryGetProperty("body",out var body)?body.GetString()??"":"";
                }
                if(entries.GetArrayLength()<100){complete=true;break;}
            }
        }
        catch(Exception) when(!token.IsCancellationRequested){}
        token.ThrowIfCancellationRequested();
        var result=string.Join("\n\n",notes.Reverse().Select(n=>"## v"+n.Key.ToString(3)+"\n"+(string.IsNullOrWhiteSpace(n.Value)?"변경 내역이 제공되지 않았습니다.":n.Value)));
        return complete?result:result+"\n\n일부 변경 내역을 불러오지 못했습니다. GitHub 릴리스에서 전체 내역을 확인할 수 있습니다.";
    }
    private const string Repo = "kjh1007/OfflinePets";
    private static readonly HttpClient Client = new();
    internal static Version Current => typeof(ReleaseUpdate).Assembly.GetName().Version!;

    static ReleaseUpdate() => Client.DefaultRequestHeaders.UserAgent.ParseAdd("OfflinePets/" + Current.ToString(3));

    internal static bool Transient(Exception ex) => ex switch
    {
        HttpRequestException h => h.StatusCode is { } status
            ? (int)status is 408 or 429 or 502 or 503 or 504
            : h.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.ResponseEnded,
        OperationCanceledException => true,
        _ => false
    };

    private static async Task<HttpResponseMessage> GetAsync(string stage, Uri uri, CancellationToken token)
    {
        for (int attempt=1; ; attempt++)
        {
            try
            {
                var response=await Client.GetAsync(uri,uri.Host=="api.github.com"
                    ? HttpCompletionOption.ResponseContentRead : HttpCompletionOption.ResponseHeadersRead,token);
                if (response.IsSuccessStatusCode) return response;
                using (response) response.EnsureSuccessStatusCode();
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                Diagnostics.Write($"update {stage} attempt={attempt}",ex);
                if (attempt>=2 || !Transient(ex)) throw;
                await Task.Delay(1500,token);
            }
        }
    }

    internal static async Task<ReleaseUpdate?> CheckAsync(CancellationToken token)
    {
        using var response = await GetAsync("버전 확인",new Uri($"https://api.github.com/repos/{Repo}/releases/latest"), token);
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
        return new(version, url, digest[7..], asset.GetProperty("size").GetInt64()) {LatestNotes=release.TryGetProperty("body",out var body)?body.GetString()??"":""};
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
            using var response = await GetAsync("파일 다운로드",Url,token);
            response.EnsureSuccessStatusCode();
            await using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                await response.Content.CopyToAsync(file, timeout.Token);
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
