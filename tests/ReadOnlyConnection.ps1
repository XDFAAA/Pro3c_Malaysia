param([string]$ConfigurationPath = (Join-Path $PSScriptRoot '..\App.config'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Data
$config = New-Object Xml.XmlDocument
$config.Load([IO.Path]::GetFullPath($ConfigurationPath))
$builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder($config.SelectSingleNode('/configuration/connectionStrings/add[@name="MainDb"]').GetAttribute('connectionString'))
$builder['Connect Timeout'] = 5
$builder['Application Name'] = 'TempSN_Collector_ReadOnlyReview'
$connection = New-Object System.Data.SqlClient.SqlConnection($builder.ConnectionString)
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandTimeout = 10
    $sql = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\Database\004_ReadOnly_Diagnostics.sql'))
    $command.CommandText = [regex]::Replace($sql, '(?im)^\s*GO\s*$', '')
    $adapter = New-Object System.Data.SqlClient.SqlDataAdapter($command)
    $data = New-Object System.Data.DataSet
    [void]$adapter.Fill($data)
    for ($index=0; $index -lt $data.Tables.Count; $index++) {
        $rows = @($data.Tables[$index].Rows | ForEach-Object {
            $row = @{}
            foreach ($column in $data.Tables[$index].Columns) { $row[$column.ColumnName] = $_[$column.ColumnName] }
            $row
        })
        [pscustomobject]@{ResultSet=$index;Rows=$rows} | ConvertTo-Json -Compress -Depth 5
    }
} catch {
    $problem = $_.Exception
    $sqlNumber = ''
    while ($null -ne $problem) {
        if ($problem -is [System.Data.SqlClient.SqlException]) { $sqlNumber = $problem.Number.ToString() }
        if ($null -eq $problem.InnerException) { break }
        $problem = $problem.InnerException
    }
    Write-Output ('READONLY_DB_UNAVAILABLE SQL=' + $sqlNumber + ' TYPE=' + $problem.GetType().Name)
    exit 2
} finally { $connection.Dispose() }
