$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
dotnet build .\OfflinePets.sln -c Debug
if($LASTEXITCODE -ne 0){throw 'Build failed.'}
$exe=Join-Path $PSScriptRoot 'OfflinePets\bin\Debug\net8.0-windows\OfflinePets.exe'
$report=Join-Path ([System.IO.Path]::GetTempPath()) ('OfflinePets-selftest-'+[guid]::NewGuid().ToString('N')+'.txt')
try {
  $process=Start-Process -FilePath $exe -ArgumentList @('--self-test',('"'+$report+'"')) -PassThru -Wait
  if(Test-Path $report){Get-Content $report}
  if($process.ExitCode -ne 0 -or !(Test-Path $report)){throw "Self-test failed: $($process.ExitCode)"}
  Write-Host 'Self-test passed.'
} finally { if(Test-Path $report){Remove-Item $report} }
