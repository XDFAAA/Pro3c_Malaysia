$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Data
$config = New-Object Xml.XmlDocument
$config.Load((Join-Path $PSScriptRoot '..\App.config'))
$builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder($config.SelectSingleNode('/configuration/connectionStrings/add[@name="MainDb"]').GetAttribute('connectionString'))
$builder['Connect Timeout'] = 5
$builder['Application Name'] = 'TempSN_Collector_TempTableTests'
$connection = New-Object System.Data.SqlClient.SqlConnection($builder.ConnectionString)
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandTimeout = 20
    $command.CommandText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DatabaseContract.sql'))
    $adapter = New-Object System.Data.SqlClient.SqlDataAdapter($command)
    $results = New-Object System.Data.DataTable
    [void]$adapter.Fill($results)
    foreach ($row in $results.Rows) { Write-Output ($row.test_name + ': ' + $row.passed) }
    if ($results.Rows.Count -eq 0 -or @($results.Rows | Where-Object { -not $_.passed }).Count -gt 0) { throw 'Database contract checks failed.' }
    Write-Output ('TEMP_TABLE_CHECKS_PASS=' + $results.Rows.Count)
} finally { $connection.Dispose() }
