Imports System.Diagnostics
Imports System.Net

Public Class ScanRecord
    Public Property Station As String
    Public Property SerialNumber As String
    Public Property Model As String
    Public Property WorkOrder As String
    Public Property ScanTime As DateTime
    Public Property EmployeeNumber As String
    Public Property OperationId As String
    Public Property RecordIp As String
    Public ReadOnly Property RecordIpDisplay As String
        Get
            Dim normalized As String = Nothing
            If RecordIpRules.TryNormalize(RecordIp, normalized) Then Return normalized
            Return If(String.IsNullOrWhiteSpace(RecordIp), "—", "舊資料：" & RecordIp)
        End Get
    End Property
    Public Property Recovered As Boolean
    Public ReadOnly Property ActualStation As String
        Get
            Return InputRules.StationKey(Station)
        End Get
    End Property
End Class

Public Class ScanRequest
    Public Property OperationId As String = "TSN:" & Guid.NewGuid().ToString("N")
    Public Property SerialNumber As String
    Public Property EmployeeNumber As String
    Public Property ScanTime As DateTime
    ' 重試沿用第一次讀取的快照，避免重掃時 WIP 已移站。
    Public Property Snapshot As ScanRecord
End Class

Public Module RecordIpRules
    Public Function TryNormalize(value As String, ByRef normalized As String) As Boolean
        normalized = Nothing
        Dim raw = If(value, "").Trim()
        If raw.Length = 0 Then Return False
        Dim address As IPAddress = Nothing
        If raw.Contains(":") Then
            If Not IPAddress.TryParse(raw, address) OrElse address.AddressFamily <> Net.Sockets.AddressFamily.InterNetworkV6 Then Return False
        Else
            Dim parts = raw.Split("."c)
            If parts.Length <> 4 Then Return False
            Dim bytes(3) As Byte
            For index As Integer = 0 To 3
                If Not Byte.TryParse(parts(index), Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, bytes(index)) Then Return False
            Next
            address = New IPAddress(bytes)
        End If
        If address.Equals(IPAddress.Any) OrElse address.Equals(IPAddress.IPv6Any) Then Return False
        normalized = address.ToString()
        Return True
    End Function
End Module

Public Class EmployeeInfo
    Public Property Number As String
    Public Property Name As String
    Public ReadOnly Property DisplayText As String
        Get
            Return Number & If(String.IsNullOrWhiteSpace(Name), "", "  " & Name)
        End Get
    End Property
End Class

Public Class StartupInfo
    Public Property ServerTime As DateTime
    Public Property EmployeeStatusChecked As Boolean
    Public Property Notes As String
End Class

Public Class DatabaseSummary
    Public Property DistinctSnCount As Long
    Public Property ServerTime As DateTime
End Class

Public Class ScanIssue
    Public Property SerialNumber As String
    Public Property ScanTime As DateTime
    Public Property Message As String
    Public Property OperationId As String
End Class

Public Class ScanFailureException
    Inherits InvalidOperationException
    Public ReadOnly Property Uncertain As Boolean
    Public ReadOnly Property PauseQueue As Boolean
    Public Sub New(message As String, inner As Exception, uncertainResult As Boolean, pause As Boolean)
        MyBase.New(message, inner)
        Uncertain = uncertainResult
        PauseQueue = pause
    End Sub
End Class

Public Class InputValidationException
    Inherits ArgumentException
    Public Sub New(message As String)
        MyBase.New(message)
    End Sub
End Class

Public Interface IScanRepository
    Function InitializeAsync() As Task(Of StartupInfo)
    Function GetEmployeeAsync(employee As String) As Task(Of EmployeeInfo)
    Function SaveScanAsync(request As ScanRequest) As Task(Of ScanRecord)
    Function FindRequestAsync(request As ScanRequest) As Task(Of ScanRecord)
    Function GetSummaryAsync() As Task(Of DatabaseSummary)
    Function GetHistoryAsync(serialNumber As String) As Task(Of List(Of ScanRecord))
End Interface

Public Class ScanClock
    Private origin As DateTime = DateTime.Now
    Private ReadOnly elapsed As Stopwatch = Stopwatch.StartNew()
    Private synchronized As Boolean
    Public ReadOnly Property IsSynchronized As Boolean
        Get
            Return synchronized
        End Get
    End Property
    Public Sub Synchronize(serverTime As DateTime)
        origin = serverTime
        elapsed.Restart()
        synchronized = True
    End Sub
    Public Function Now() As DateTime
        Return origin.Add(elapsed.Elapsed)
    End Function
End Class

Public Module InputRules
    Public Function RequiredText(value As String, field As String, maximum As Integer) As String
        Dim result = If(value, String.Empty).Trim()
        If result.Length = 0 Then Throw New InputValidationException("請輸入" & field & "。")
        If result.Length > maximum Then Throw New InputValidationException(field & "不可超過 " & maximum.ToString() & " 個字元。")
        For Each ch As Char In result
            If Char.IsControl(ch) Then Throw New InputValidationException(field & "不可包含換行或控制字元。")
        Next
        Return result
    End Function
    Public Function StationKey(station As String) As String
        Dim value = If(station, "").Trim()
        ' 四碼站位 + 一碼狀態；其他長度保留原值。
        Return If(value.Length = 5, value.Substring(0, 4), value)
    End Function
End Module
