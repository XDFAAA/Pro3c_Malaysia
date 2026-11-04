param([string]$MSBuildPath = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if (-not $MSBuildPath) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $MSBuildPath = & $vswhere -latest -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' |
            Where-Object { Test-Path -LiteralPath (Join-Path (Split-Path $_) 'Roslyn\Microsoft.VisualBasic.Core.targets') } |
            Select-Object -First 1
    }
}
if ($MSBuildPath) {
    & $MSBuildPath (Join-Path $PSScriptRoot 'TempSN_Collector.sln') /t:Build /p:Configuration=Release /v:minimal /nologo
} else {
    & dotnet msbuild (Join-Path $PSScriptRoot 'TempSN_Collector.sln') /t:Build /p:Configuration=Release /v:minimal /nologo
}
if ($LASTEXITCODE -ne 0) { throw '專案建置失敗。' }
$destination = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $PSScriptRoot 'dist\TempSN_Collector' }
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$targetConfig = Join-Path $destination 'TempSN_Collector.exe.config'
if (-not (Test-Path -LiteralPath $targetConfig)) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\Release\TempSN_Collector.exe.config') -Destination $targetConfig
} else {
    $existingConfig = New-Object Xml.XmlDocument
    $existingConfig.Load($targetConfig)
    if ($null -eq $existingConfig.SelectSingleNode('/configuration/connectionStrings/add[@name="MainDb"]')) { throw '現場設定缺少 MainDb，已保留原檔，請手動核對。' }
    Write-Host '已保留執行資料夾既有的連線設定。'
}
foreach ($name in @('TempSN_Collector.exe', 'TempSN_Collector.pdb', 'ExcelDataReader.dll')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('bin\Release\' + $name)) -Destination $destination -Force
}
Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Database') -Filter '*.sql' | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $destination -Force
}
foreach ($name in @('README.md', '驗證結果.md')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $destination -Force }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'lib\ExcelDataReader.LICENSE.txt') -Destination $destination -Force
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $destination 'TempSN_Collector.exe')).FileVersion
$packageName = 'TempSN_Collector_{0}.zip' -f ([version]$version).ToString(3)
$packagePath = Join-Path (Split-Path $destination -Parent) $packageName
$temporaryPackage = $packagePath + '.tmp-' + [Guid]::NewGuid().ToString('N')
Add-Type -AssemblyName System.IO.Compression
$archiveStream = [IO.File]::Open($temporaryPackage, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
$archive = New-Object IO.Compression.ZipArchive($archiveStream, [IO.Compression.ZipArchiveMode]::Create, $false)
try {
    $packageFiles = @('TempSN_Collector.exe','TempSN_Collector.pdb','TempSN_Collector.exe.config','ExcelDataReader.dll','ExcelDataReader.LICENSE.txt','README.md','驗證結果.md')
    $packageFiles += @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Database') -Filter '*.sql' | ForEach-Object { $_.Name })
    foreach ($name in $packageFiles) {
        $entry = $archive.CreateEntry(((Split-Path $destination -Leaf) + '/' + $name), [IO.Compression.CompressionLevel]::Optimal)
        $inputStream = [IO.File]::Open((Join-Path $destination $name), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        try {
            $entryStream = $entry.Open()
            try { $inputStream.CopyTo($entryStream) } finally { $entryStream.Dispose() }
        } finally { $inputStream.Dispose() }
    }
} catch {
    $archive.Dispose()
    $archiveStream.Dispose()
    if (Test-Path -LiteralPath $temporaryPackage) { Remove-Item -LiteralPath $temporaryPackage -Force }
    throw
} finally { $archive.Dispose(); $archiveStream.Dispose() }
Move-Item -LiteralPath $temporaryPackage -Destination $packagePath -Force
Write-Host "執行檔資料夾：$destination"
Write-Host "執行包：$packageName"
