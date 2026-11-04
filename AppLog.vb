Imports System.Data.SqlClient
Imports System.IO
Imports System.Reflection
Imports System.Text

Public Module AppLog
    Public Property RootDirectory As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TempSN_Collector", "Logs")
    Private ReadOnly gate As New Object()
    Public Sub Write(action As String, request As ScanRequest, Optional problem As Exception = Nothing)
        Try
            Dim code As String = ""
            Dim item = problem
            While item IsNot Nothing
                Dim sql = TryCast(item, SqlException)
                If sql IsNot Nothing Then code = sql.Number.ToString()
                item = item.InnerException
            End While
            ' 不記錄例外原文與連線字串，避免密碼進入日誌。
            Dim fields As String() = {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"), Assembly.GetExecutingAssembly().GetName().Version.ToString(), action,
                If(request Is Nothing, "", request.OperationId), If(request Is Nothing, "", request.SerialNumber),
                If(request Is Nothing, "", request.EmployeeNumber), Environment.MachineName, If(problem Is Nothing, "", problem.GetType().Name), code}
            For i As Integer = 0 To fields.Length - 1
                fields(i) = If(fields(i), "").Replace(vbCr, " ").Replace(vbLf, " ").Replace(vbTab, " ")
            Next
            SyncLock gate
                Directory.CreateDirectory(RootDirectory)
                File.AppendAllText(Path.Combine(RootDirectory, DateTime.Now.ToString("yyyy-MM-dd") & ".log"), String.Join(vbTab, fields) & Environment.NewLine, New UTF8Encoding(False))
            End SyncLock
        Catch
            ' 日誌失敗不改變保存結果。
        End Try
    End Sub
End Module
