Imports System.Configuration
Imports System.Text.RegularExpressions

Public Class AppOptions
    Public Property SiteName As String = "SN 記錄站"
    Public Property QueueLimit As Integer = 50000
    Public Property VisibleRecordLimit As Integer = 500
    Public Property CommandTimeout As Integer = 15
    Public Property RefreshSeconds As Integer = 15
    Public Property EmployeeNameColumn As String = ""
    Public Property EmployeeActiveColumn As String = ""
    Public Property EmployeeActiveValue As String = ""
    Public Shared Function Load() As AppOptions
        Dim result As New AppOptions()
        result.SiteName = Setting("SiteName", result.SiteName)
        result.QueueLimit = NumberSetting("QueueLimit", result.QueueLimit, 1, 50000)
        result.VisibleRecordLimit = NumberSetting("VisibleRecordLimit", 500, 20, 2000)
        result.CommandTimeout = NumberSetting("CommandTimeoutSeconds", 15, 3, 60)
        result.RefreshSeconds = NumberSetting("DatabaseRefreshSeconds", 15, 5, 300)
        result.EmployeeNameColumn = Setting("EmployeeNameColumn", "")
        result.EmployeeActiveColumn = Setting("EmployeeActiveColumn", "")
        result.EmployeeActiveValue = Setting("EmployeeActiveValue", "")
        For Each identifier In New String() {result.EmployeeNameColumn, result.EmployeeActiveColumn}
            If identifier.Length > 0 AndAlso Not Regex.IsMatch(identifier, "^[A-Za-z_][A-Za-z0-9_]*$") Then Throw New InvalidOperationException("員工欄位設定格式不正確。")
        Next
        If result.EmployeeActiveColumn.Length > 0 AndAlso result.EmployeeActiveValue.Length = 0 Then Throw New InvalidOperationException("設定在職狀態欄位時，必須同時設定有效狀態值。")
        Return result
    End Function
    Private Shared Function Setting(key As String, fallback As String) As String
        Return If(ConfigurationManager.AppSettings(key), fallback).Trim()
    End Function
    Private Shared Function NumberSetting(key As String, fallback As Integer, minimum As Integer, maximum As Integer) As Integer
        Dim raw = ConfigurationManager.AppSettings(key)
        If raw Is Nothing Then Return fallback
        Dim value As Integer
        If Not Integer.TryParse(raw, value) OrElse value < minimum OrElse value > maximum Then Throw New InvalidOperationException("設定 " & key & " 的數值超出允許範圍。")
        Return value
    End Function
End Class
