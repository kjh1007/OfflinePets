param([ValidateSet('win-x64','win-arm64')][string]$Runtime='win-x64')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dest=Join-Path $PSScriptRoot "publish\$Runtime"
dotnet publish .\OfflinePets\OfflinePets.csproj -c Release -r $Runtime --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -p:PublishTrimmed=false -o $dest
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
Write-Host "EXE: $dest\OfflinePets.exe"
