Imports System.Data
Imports System.Data.SqlClient

Public Class ScanRepository
    Implements IScanRepository
    Private ReadOnly connectionString As String
    Private ReadOnly options As AppOptions
    Private ReadOnly initGate As New Object()
    Private initialization As Task(Of StartupInfo)
    Private ReadOnly columns As New Dictionary(Of String, ColumnInfo)(StringComparer.OrdinalIgnoreCase)
    Private employeeNameColumn As String = ""
    Private Const RecordFields As String = "station,sn_no,model,mo_no,scan_datetime,emp_no,str1,str2"

    Private Class ColumnInfo
        Public Kind As SqlDbType
        Public Size As Integer
        Public Computed As Boolean
    End Class

    Public Sub New(value As String, Optional settings As AppOptions = Nothing)
        connectionString = value
        options = If(settings, New AppOptions())
    End Sub
    Public Function InitializeAsync() As Task(Of StartupInfo) Implements IScanRepository.InitializeAsync
        SyncLock initGate
            If initialization Is Nothing OrElse initialization.IsFaulted OrElse initialization.IsCanceled Then initialization = InitializeCoreAsync()
            Return initialization
        End SyncLock
    End Function
    Private Async Function InitializeCoreAsync() As Task(Of StartupInfo)
        Try
            Using connection = Await OpenAsync()
                columns.Clear()
                Const sql As String = "SELECT t.name,c.name,ty.name,c.max_length,c.is_computed FROM sys.tables t " &
                    "JOIN sys.columns c ON c.object_id=t.object_id JOIN sys.types ty ON ty.user_type_id=c.user_type_id " &
                    "WHERE t.schema_id=SCHEMA_ID('dbo') AND t.name IN ('employee','wip','TempSN');"
                Using command = MakeCommand(connection, sql)
                    Using reader = Await command.ExecuteReaderAsync()
                        While Await reader.ReadAsync()
                            Dim typeName = reader.GetString(2)
                            Dim kind As SqlDbType
                            If Not [Enum].TryParse(typeName, True, kind) Then Continue While
                            Dim length = Convert.ToInt32(reader.GetValue(3))
                            If kind = SqlDbType.NVarChar OrElse kind = SqlDbType.NChar Then length = If(length < 0, -1, length \ 2)
                            columns(reader.GetString(0) & "." & reader.GetString(1)) = New ColumnInfo With {.Kind = kind, .Size = length, .Computed = reader.GetBoolean(4)}
                        End While
                    End Using
                End Using
                For Each key In New String() {"employee.emp_no", "wip.sn_no", "wip.sn_st_prop", "wip.mo_no", "wip.model", "TempSN.station", "TempSN.sn_no", "TempSN.model", "TempSN.mo_no", "TempSN.scan_datetime", "TempSN.emp_no", "TempSN.str1", "TempSN.str2", "TempSN.station_key"}
                    If Not columns.ContainsKey(key) Then Throw New InvalidOperationException("缺少欄位 " & key & "，請核對資料庫並執行 003 升級腳本。")
                Next
                For Each key In New String() {"employee.emp_no", "wip.sn_no", "wip.sn_st_prop", "wip.mo_no", "wip.model"}
                    If Not IsText(columns(key).Kind) Then Throw New InvalidOperationException("來源欄位 " & key & " 必須是文字型別。")
                Next
                Dim targetLengths As New Dictionary(Of String, Integer) From {{"station", 50}, {"sn_no", 100}, {"model", 100}, {"mo_no", 50}, {"emp_no", 50}, {"str1", 36}, {"str2", 255}}
                For Each pair In targetLengths
                    Dim field = columns("TempSN." & pair.Key)
                    If field.Kind <> SqlDbType.NVarChar OrElse (field.Size <> -1 AndAlso field.Size < pair.Value) Then Throw New InvalidOperationException("TempSN." & pair.Key & " 型別或長度與程式不符，請核對建表腳本。")
                Next
                If columns("TempSN.scan_datetime").Kind <> SqlDbType.DateTime2 OrElse Not columns("TempSN.station_key").Computed Then Throw New InvalidOperationException("TempSN 時間或站位計算欄位不符，請執行 003 升級腳本。")
                employeeNameColumn = options.EmployeeNameColumn
                If employeeNameColumn.Length = 0 Then
                    For Each candidate In New String() {"emp_name", "emp_cname", "employee_name", "cn_name", "empname"}
                        If columns.ContainsKey("employee." & candidate) Then
                            employeeNameColumn = candidate
                            Exit For
                        End If
                    Next
                End If
                For Each name In New String() {employeeNameColumn, options.EmployeeActiveColumn}
                    If name.Length > 0 AndAlso Not columns.ContainsKey("employee." & name) Then Throw New InvalidOperationException("設定的員工欄位不存在，請核對員工欄位設定。")
                Next
                If options.EmployeeActiveColumn.Length > 0 Then ActiveValue()
                Const indexSql As String = "SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.TempSN') " &
                    "AND is_unique=1 AND is_disabled=0 AND ((name='UX_TempSN_actual_station_sn' AND INDEX_COL('dbo.TempSN',index_id,1)='station_key' AND INDEX_COL('dbo.TempSN',index_id,2)='sn_no') " &
                    "OR (name='UX_TempSN_request' AND INDEX_COL('dbo.TempSN',index_id,1)='str1'));"
                Using command = MakeCommand(connection, indexSql)
                    If Convert.ToInt32(Await command.ExecuteScalarAsync()) <> 2 Then Throw New InvalidOperationException("缺少站位或操作編號唯一索引，請先執行 003 升級腳本；若有歷史衝突，請交由管理人員確認。")
                End Using
                Dim employeeProjection = "emp_no" & If(employeeNameColumn.Length = 0, "", "," & Quote(employeeNameColumn))
                Using command = MakeCommand(connection, "SELECT TOP (0) " & employeeProjection & " FROM dbo.employee; SELECT TOP (0) sn_no,sn_st_prop,mo_no,model FROM dbo.wip; SELECT TOP (0) " & RecordFields & " FROM dbo.TempSN; SELECT HAS_PERMS_BY_NAME('dbo.TempSN','OBJECT','INSERT');")
                    Using reader = Await command.ExecuteReaderAsync()
                        While Await reader.NextResultAsync()
                            If reader.FieldCount = 1 AndAlso Await reader.ReadAsync() Then
                                If reader.IsDBNull(0) OrElse Convert.ToInt32(reader.GetValue(0)) <> 1 Then Throw New InvalidOperationException("目前帳號沒有 TempSN 新增權限。")
                            End If
                        End While
                    End Using
                End Using
                Using command = MakeCommand(connection, "SELECT SYSDATETIME();")
                    Return New StartupInfo With {.ServerTime = Convert.ToDateTime(Await command.ExecuteScalarAsync()), .EmployeeStatusChecked = options.EmployeeActiveColumn.Length > 0,
                        .Notes = If(options.EmployeeActiveColumn.Length = 0, "未設定員工在職條件，僅校驗工號是否存在。", "已啟用員工在職條件。")}
                End Using
            End Using
        Catch ex As SqlException
            AppLog.Write("startup-failed", Nothing, ex)
            Throw DatabaseFailure(ex, False)
        End Try
    End Function

    Public Async Function GetEmployeeAsync(employee As String) As Task(Of EmployeeInfo) Implements IScanRepository.GetEmployeeAsync
        employee = InputRules.RequiredText(employee, "工號", 50)
        Await InitializeAsync()
        Try
            Using connection = Await OpenAsync()
                Return Await ReadEmployeeAsync(connection, Nothing, employee)
            End Using
        Catch ex As SqlException
            Throw DatabaseFailure(ex, False)
        End Try
    End Function
    Private Async Function ReadEmployeeAsync(connection As SqlConnection, transaction As SqlTransaction, employee As String) As Task(Of EmployeeInfo)
        Dim nameExpression = If(employeeNameColumn.Length = 0, "N''", Quote(employeeNameColumn))
        Dim sql = "SELECT TOP (2) emp_no," & nameExpression & " FROM dbo.employee WHERE emp_no=@employee"
        If options.EmployeeActiveColumn.Length > 0 Then sql &= " AND " & Quote(options.EmployeeActiveColumn) & "=@active"
        Using command = MakeCommand(connection, sql, transaction)
            AddSource(command, "@employee", employee, "employee.emp_no")
            If options.EmployeeActiveColumn.Length > 0 Then
                AddSource(command, "@active", ActiveValue(), "employee." & options.EmployeeActiveColumn)
            End If
            Using reader = Await command.ExecuteReaderAsync()
                If Not Await reader.ReadAsync() Then Return Nothing
                Dim result As New EmployeeInfo With {.Number = Convert.ToString(reader.GetValue(0)).Trim(), .Name = Convert.ToString(reader.GetValue(1)).Trim()}
                If Await reader.ReadAsync() Then Throw New InvalidOperationException("員工資料有重複工號，請聯絡管理人員。")
                Return result
            End Using
        End Using
    End Function

    Public Async Function SaveScanAsync(request As ScanRequest) As Task(Of ScanRecord) Implements IScanRepository.SaveScanAsync
        ValidateRequest(request)
        Await InitializeAsync()
        Dim attempted As Boolean = False
        Dim failure As Exception = Nothing
        Try
            Using connection = Await OpenAsync()
                Using transaction = connection.BeginTransaction()
                    Dim previous = Await ReadRequestAsync(connection, transaction, request)
                    If previous IsNot Nothing Then
                        previous.Recovered = True
                        Return previous
                    End If
                    If Await ReadEmployeeAsync(connection, transaction, request.EmployeeNumber) Is Nothing Then Throw New InputValidationException("工號不存在或已停用，請切換工號重新登入。")
                    If request.Snapshot Is Nothing Then
                        Const lookupSql As String = "SELECT TOP (2) sn_no,sn_st_prop,mo_no,model,CONVERT(NVARCHAR(48),CONNECTIONPROPERTY('client_net_address')) AS record_ip FROM dbo.wip WHERE sn_no=@sn;"
                        Using command = MakeCommand(connection, lookupSql, transaction)
                            AddSource(command, "@sn", request.SerialNumber, "wip.sn_no")
                            Using reader = Await command.ExecuteReaderAsync()
                                If Not Await reader.ReadAsync() Then Throw New InputValidationException("WIP 中查無此 SN，未儲存。")
                                request.Snapshot = New ScanRecord With {.SerialNumber = RequiredValue(reader, 0, "SN", 100), .Station = RequiredValue(reader, 1, "目前站位", 50),
                                    .WorkOrder = RequiredValue(reader, 2, "工令", 50), .Model = RequiredValue(reader, 3, "機種", 100), .ScanTime = request.ScanTime,
                                    .EmployeeNumber = request.EmployeeNumber, .OperationId = request.OperationId, .RecordIp = ReadClientIp(reader, 4)}
                                If Await reader.ReadAsync() Then Throw New InputValidationException("此 SN 對應多筆 WIP 資料，未儲存。")
                            End Using
                        End Using
                    End If
                    Dim record = request.Snapshot
                    Using command = MakeCommand(connection, "INSERT dbo.TempSN (" & RecordFields & ") VALUES (@station,@sn,@model,@mo,@time,@employee,@request,@recordIp);", transaction)
                        command.Parameters.Add("@station", SqlDbType.NVarChar, 50).Value = record.Station
                        command.Parameters.Add("@sn", SqlDbType.NVarChar, 100).Value = record.SerialNumber
                        command.Parameters.Add("@model", SqlDbType.NVarChar, 100).Value = record.Model
                        command.Parameters.Add("@mo", SqlDbType.NVarChar, 50).Value = record.WorkOrder
                        Dim time = command.Parameters.Add("@time", SqlDbType.DateTime2)
                        time.Scale = 3
                        time.Value = record.ScanTime
                        command.Parameters.Add("@employee", SqlDbType.NVarChar, 50).Value = record.EmployeeNumber
                        command.Parameters.Add("@request", SqlDbType.NVarChar, 255).Value = record.OperationId
                        command.Parameters.Add("@recordIp", SqlDbType.NVarChar, 255).Value = record.RecordIp
                        AppLog.Write("insert-start", request)
                        attempted = True
                        Await command.ExecuteNonQueryAsync()
                    End Using
                    transaction.Commit()
                    AppLog.Write("saved", request)
                    Return record
                End Using
            End Using
        Catch ex As Exception
            failure = ex
        End Try
        ' 原交易連線已釋放，再用新連線核對操作編號。沒有自動重送 INSERT。
        If attempted Then
            Try
                Dim recovered = Await FindRequestAsync(request)
                If recovered IsNot Nothing Then
                    recovered.Recovered = True
                    AppLog.Write("save-confirmed", request)
                    Return recovered
                End If
            Catch ex As Exception
                AppLog.Write("confirmation-failed", request, ex)
            End Try
        End If
        AppLog.Write("save-failed", request, failure)
        Dim sqlFailure = TryCast(failure, SqlException)
        If sqlFailure IsNot Nothing Then
            If sqlFailure.Number = 2601 OrElse sqlFailure.Number = 2627 Then Throw New InputValidationException("此 SN 在目前實際站位已掃描，未新增重複記錄。")
            Throw DatabaseFailure(sqlFailure, attempted)
        End If
        If Not attempted AndAlso (TypeOf failure Is InputValidationException OrElse TypeOf failure Is ScanFailureException) Then Throw failure
        Throw New ScanFailureException(If(attempted, "保存結果尚未確認，請按「核對／重試本筆」。", "保存前檢查未完成，請聯絡管理人員或確認連線後重試。"), failure, attempted, True)
    End Function

    Public Async Function FindRequestAsync(request As ScanRequest) As Task(Of ScanRecord) Implements IScanRepository.FindRequestAsync
        ValidateRequest(request)
        Await InitializeAsync()
        Try
            Using connection = Await OpenAsync()
                Return Await ReadRequestAsync(connection, Nothing, request)
            End Using
        Catch ex As SqlException
            Throw DatabaseFailure(ex, True)
        End Try
    End Function
    Private Async Function ReadRequestAsync(connection As SqlConnection, transaction As SqlTransaction, request As ScanRequest) As Task(Of ScanRecord)
        Using command = MakeCommand(connection, "SELECT TOP (2) " & RecordFields & " FROM dbo.TempSN WHERE str1=@request;", transaction)
            command.Parameters.Add("@request", SqlDbType.NVarChar, 255).Value = request.OperationId
            Using reader = Await command.ExecuteReaderAsync()
                If Not Await reader.ReadAsync() Then Return Nothing
                Dim result = ReadRecord(reader)
                If Not result.SerialNumber.Equals(request.SerialNumber, StringComparison.OrdinalIgnoreCase) OrElse Not result.EmployeeNumber.Equals(request.EmployeeNumber, StringComparison.OrdinalIgnoreCase) Then Throw New ScanFailureException("操作編號對應資料不符，請聯絡管理人員。", Nothing, True, True)
                If Await reader.ReadAsync() Then Throw New ScanFailureException("操作編號對應多筆資料，請聯絡管理人員。", Nothing, True, True)
                Return result
            End Using
        End Using
    End Function
    Public Async Function GetSummaryAsync() As Task(Of DatabaseSummary) Implements IScanRepository.GetSummaryAsync
        Await InitializeAsync()
        Try
            Using connection = Await OpenAsync()
                Using command = MakeCommand(connection, "SELECT COUNT_BIG(DISTINCT sn_no) FROM dbo.TempSN; SELECT SYSDATETIME();")
                    Using reader = Await command.ExecuteReaderAsync()
                        Await reader.ReadAsync()
                        Dim count = Convert.ToInt64(reader.GetValue(0))
                        Await reader.NextResultAsync()
                        Await reader.ReadAsync()
                        Return New DatabaseSummary With {.DistinctSnCount = count, .ServerTime = reader.GetDateTime(0)}
                    End Using
                End Using
            End Using
        Catch ex As SqlException
            Throw DatabaseFailure(ex, False)
        End Try
    End Function
    Public Async Function GetHistoryAsync(serialNumber As String) As Task(Of List(Of ScanRecord)) Implements IScanRepository.GetHistoryAsync
        serialNumber = InputRules.RequiredText(serialNumber, "SN", 100)
        Await InitializeAsync()
        Try
            Using connection = Await OpenAsync()
                Using command = MakeCommand(connection, "SELECT TOP (100) " & RecordFields & " FROM dbo.TempSN WHERE sn_no=@sn ORDER BY scan_datetime DESC,station;")
                    command.Parameters.Add("@sn", SqlDbType.NVarChar, 100).Value = serialNumber
                    Using reader = Await command.ExecuteReaderAsync()
                        Dim result As New List(Of ScanRecord)()
                        While Await reader.ReadAsync()
                            result.Add(ReadRecord(reader))
                        End While
                        Return result
                    End Using
                End Using
            End Using
        Catch ex As SqlException
            Throw DatabaseFailure(ex, False)
        End Try
    End Function

    Private Async Function OpenAsync() As Task(Of SqlConnection)
        Dim connection As SqlConnection = Nothing
        Try
            Dim builder As New SqlConnectionStringBuilder(connectionString) With {.WorkstationID = Environment.MachineName}
            connection = New SqlConnection(builder.ConnectionString)
            Await connection.OpenAsync()
            Using command = MakeCommand(connection, "SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;")
                Await command.ExecuteNonQueryAsync()
            End Using
            Return connection
        Catch
            If connection IsNot Nothing Then connection.Dispose()
            Throw
        End Try
    End Function
    Private Function MakeCommand(connection As SqlConnection, sql As String, Optional transaction As SqlTransaction = Nothing) As SqlCommand
        Return New SqlCommand(sql, connection, transaction) With {.CommandTimeout = options.CommandTimeout}
    End Function
    Private Sub AddSource(command As SqlCommand, name As String, value As Object, key As String)
        Dim field = columns(key)
        If IsText(field.Kind) AndAlso field.Size > 0 AndAlso Convert.ToString(value).Length > field.Size Then Throw New InputValidationException("輸入長度超過來源欄位 " & key & "，未儲存。")
        Dim parameter = command.Parameters.Add(name, field.Kind)
        If IsText(field.Kind) Then parameter.Size = field.Size
        parameter.Value = value
    End Sub
    Private Function ActiveValue() As Object
        Dim field = columns("employee." & options.EmployeeActiveColumn)
        If IsText(field.Kind) Then Return options.EmployeeActiveValue
        If field.Kind = SqlDbType.Bit Then
            If options.EmployeeActiveValue = "1" OrElse options.EmployeeActiveValue.Equals("true", StringComparison.OrdinalIgnoreCase) Then Return True
            If options.EmployeeActiveValue = "0" OrElse options.EmployeeActiveValue.Equals("false", StringComparison.OrdinalIgnoreCase) Then Return False
            Throw New InvalidOperationException("在職狀態為 bit 型別，設定值必須為 1／0 或 true／false。")
        End If
        Dim number As Long
        If New SqlDbType() {SqlDbType.Int, SqlDbType.BigInt, SqlDbType.SmallInt, SqlDbType.TinyInt}.Contains(field.Kind) AndAlso Long.TryParse(options.EmployeeActiveValue, number) Then Return number
        Throw New InvalidOperationException("在職狀態型別或有效值無法辨識，請核對設定。")
    End Function
    Private Shared Function IsText(kind As SqlDbType) As Boolean
        Return kind = SqlDbType.VarChar OrElse kind = SqlDbType.Char OrElse kind = SqlDbType.NVarChar OrElse kind = SqlDbType.NChar
    End Function
    Private Shared Function Quote(identifier As String) As String
        Return "[" & identifier.Replace("]", "]]") & "]"
    End Function
    Private Shared Sub ValidateRequest(request As ScanRequest)
        If request Is Nothing Then Throw New ArgumentNullException("request")
        request.SerialNumber = InputRules.RequiredText(request.SerialNumber, "SN", 100)
        request.EmployeeNumber = InputRules.RequiredText(request.EmployeeNumber, "工號", 50)
        Dim identifier As Guid
        If request.OperationId Is Nothing OrElse Not request.OperationId.StartsWith("TSN:", StringComparison.Ordinal) OrElse Not Guid.TryParseExact(request.OperationId.Substring(4), "N", identifier) Then Throw New ArgumentException("掃描操作編號不正確。")
    End Sub
    Private Shared Function RequiredValue(reader As SqlDataReader, index As Integer, field As String, maximum As Integer) As String
        Dim value = Convert.ToString(reader.GetValue(index)).Trim()
        If String.IsNullOrWhiteSpace(value) Then Throw New InputValidationException("此 SN 缺少" & field & "資料，未儲存。")
        Return InputRules.RequiredText(value, field, maximum)
    End Function
    Private Shared Function ReadRecord(reader As SqlDataReader) As ScanRecord
        Return New ScanRecord With {.Station = Convert.ToString(reader.GetValue(0)).Trim(), .SerialNumber = Convert.ToString(reader.GetValue(1)).Trim(),
            .Model = Convert.ToString(reader.GetValue(2)).Trim(), .WorkOrder = Convert.ToString(reader.GetValue(3)).Trim(), .ScanTime = reader.GetDateTime(4),
            .EmployeeNumber = Convert.ToString(reader.GetValue(5)).Trim(), .OperationId = Convert.ToString(reader.GetValue(6)), .RecordIp = Convert.ToString(reader.GetValue(7))}
    End Function
    Private Shared Function ReadClientIp(reader As SqlDataReader, index As Integer) As String
        Dim result As String = Nothing
        If Not RecordIpRules.TryNormalize(Convert.ToString(reader.GetValue(index)), result) Then
            Throw New ScanFailureException("無法取得此資料庫連線的客戶端 IP，未儲存。請確認連線方式後重試。", Nothing, False, True)
        End If
        Return result
    End Function
    Private Shared Function DatabaseFailure(ex As SqlException, uncertain As Boolean) As ScanFailureException
        Dim message As String
        Select Case ex.Number
            Case 208, 207
                message = "資料表或欄位不符，請聯絡管理人員核對建表與升級腳本。"
            Case 18456, 4060, 229
                message = "資料庫登入或權限不足，請聯絡管理人員核對設定。"
            Case Else
                message = If(uncertain, "保存結果尚未確認，請按「核對／重試本筆」；不要重新建立同一筆掃描。", "資料庫暫時無法使用，請確認網路後重試。") & "（代碼 " & ex.Number.ToString() & "）"
        End Select
        Return New ScanFailureException(message, ex, uncertain, True)
    End Function
End Class
