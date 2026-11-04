$ErrorActionPreference = 'Stop'
$testRoot = Join-Path $PSScriptRoot 'output\package-check'
$destination = Join-Path $testRoot 'TempSN_Collector'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$configPath = Join-Path $destination 'TempSN_Collector.exe.config'
$text = '<?xml version="1.0"?><configuration><connectionStrings><add name="MainDb" connectionString="Data Source=CONFIG_PRESERVATION_TEST;Initial Catalog=DEMO;Integrated Security=True" /></connectionStrings></configuration>'
[IO.File]::WriteAllText($configPath, $text, (New-Object Text.UTF8Encoding($true)))
$before = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
$observer = [IO.File]::Open($configPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
try { & (Join-Path $PSScriptRoot '..\Build.ps1') -OutputDirectory $destination } finally { $observer.Dispose() }
if ($LASTEXITCODE -ne 0) { throw '測試打包失敗。' }
$after = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
if ($before -cne $after) { throw '現場設定被覆寫。' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $destination 'TempSN_Collector.exe')).FileVersion
$packageName = 'TempSN_Collector_{0}.zip' -f ([version]$version).ToString(3)
$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $testRoot $packageName))
try {
    foreach ($name in @('TempSN_Collector.exe','TempSN_Collector.exe.config','ExcelDataReader.dll','003_ActualStation_Recovery.sql','ExcelDataReader.LICENSE.txt','README.md')) {
        if (@($zip.Entries | Where-Object { $_.Name -eq $name }).Count -ne 1) { throw ('缺少或重複打包項目：' + $name) }
    }
    Write-Output 'PACKAGE_CHECK_PASS: configuration preserved; executable, DLL, SQL and license present.'
} finally { $zip.Dispose() }
