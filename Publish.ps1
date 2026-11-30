param([ValidateSet('win-x64','win-arm64')][string]$Runtime='win-x64', [ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$CertificateThumbprint, [uri]$TimestampServer)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dest=Join-Path $PSScriptRoot "publish\$Runtime"
dotnet publish .\OfflinePets\OfflinePets.csproj -c Release -r $Runtime --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -p:PublishTrimmed=false -o $dest
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
if ($CertificateThumbprint) {
    if (!$TimestampServer -or !$TimestampServer.IsAbsoluteUri) { throw 'Provide the timestamp URL from your certificate issuer.' }
    $exe=Join-Path $dest 'OfflinePets.exe'
    $signTool=(Get-Command signtool.exe -ErrorAction Stop).Source
    & $signTool sign /sha1 $CertificateThumbprint /fd SHA256 /tr $TimestampServer.AbsoluteUri /td SHA256 $exe
    if ($LASTEXITCODE -ne 0) { throw 'Authenticode signing failed.' }
    & $signTool verify /pa $exe
    if ($LASTEXITCODE -ne 0) { throw 'Authenticode verification failed.' }
}
Write-Host "EXE: $dest\OfflinePets.exe"
