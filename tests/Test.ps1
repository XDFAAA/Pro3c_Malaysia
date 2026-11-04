$ErrorActionPreference = 'Stop'
& dotnet msbuild (Join-Path $PSScriptRoot 'TempSN_Collector.Tests.vbproj') /t:Build /p:Configuration=Release /v:minimal /nologo
if ($LASTEXITCODE -ne 0) { throw '測試專案建置失敗。' }
& (Join-Path $PSScriptRoot 'output\TempSN_Collector.Tests.exe')
if ($LASTEXITCODE -ne 0) { throw '測試失敗。' }
