Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports ExcelDataReader

Public Class BatchImportResult
    Public ReadOnly Serials As New List(Of String)()
    Public ReadOnly Errors As New List(Of String)()
    Friend ReadOnly Seen As New HashSet(Of String)(StringComparer.Ordinal)
    Public Property DuplicateCount As Integer
    Public Property HeaderSkipped As Boolean
    Public Property SourceName As String
End Class

Public Module BatchImporter
    Public Function FromText(text As String, maximum As Integer) As BatchImportResult
        If text IsNot Nothing AndAlso text.Length > 2000000 Then Throw New InvalidOperationException("貼上內容過大，請分批匯入。")
        Dim result As New BatchImportResult With {.SourceName = "貼上文字"}
        Using reader As New StringReader(If(text, ""))
            ReadText(reader, result, maximum)
        End Using
        Return result
    End Function
    Public Function FromFile(path As String, maximum As Integer) As BatchImportResult
        Dim info As New FileInfo(path)
        If Not info.Exists Then Throw New InvalidOperationException("找不到匯入檔案。")
        If info.Length > 20L * 1024L * 1024L Then Throw New InvalidOperationException("檔案超過 20 MB，請分批匯入。")
        Dim result As New BatchImportResult With {.SourceName = info.Name}
        Select Case info.Extension.ToLowerInvariant()
            Case ".txt"
                Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                    Using reader As New StreamReader(stream, New UTF8Encoding(False, True), True)
                        Try
                            ReadText(reader, result, maximum)
                        Catch ex As DecoderFallbackException
                            Throw New InvalidOperationException("TXT 編碼無法辨識，請另存為 UTF-8 或含 BOM 的 Unicode 文字檔。")
                        End Try
                    End Using
                End Using
            Case ".xls", ".xlsx"
                If info.Extension.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) Then CheckWorkbookSize(path)
                Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                    Using reader = ExcelReaderFactory.CreateReader(stream)
                        Dim usedSheets As Integer = 0
                        Dim sheetCount As Integer = 0
                        Do
                            sheetCount += 1
                            If sheetCount > 100 OrElse reader.FieldCount > 256 Then Throw New InvalidOperationException("工作簿範圍過大，請只保留單欄 SN。")
                            Dim sheetUsed As Boolean = False
                            Dim row As Integer = 0
                            Dim usedColumn As Integer = -1
                            While reader.Read()
                                row += 1
                                If row > maximum + 1000 Then Throw New InvalidOperationException("工作表列數過多，請移除多餘內容後分批匯入。")
                                Dim populated As New List(Of Integer)()
                                For column As Integer = 0 To reader.FieldCount - 1
                                    Dim cell = reader.GetValue(column)
                                    If cell IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(Convert.ToString(cell, CultureInfo.InvariantCulture)) Then populated.Add(column)
                                Next
                                If populated.Count = 0 Then Continue While
                                sheetUsed = True
                                If populated.Count <> 1 OrElse (usedColumn >= 0 AndAlso usedColumn <> populated(0)) Then
                                    AddError(result, reader.Name & " 第 " & row.ToString() & " 列：僅允許一欄 SN。")
                                    Continue While
                                End If
                                usedColumn = populated(0)
                                Dim value = reader.GetValue(usedColumn)
                                If Not TypeOf value Is String Then
                                    AddError(result, reader.Name & " 第 " & row.ToString() & " 列：SN 必須使用文字格式，避免前導零或長數字遺失。")
                                    Continue While
                                End If
                                AddSerial(result, DirectCast(value, String), reader.Name & " 第 " & row.ToString() & " 列", maximum)
                            End While
                            If sheetUsed Then usedSheets += 1
                        Loop While reader.NextResult()
                        If usedSheets > 1 Then AddError(result, "僅允許一個非空白工作表，請分開匯入。")
                    End Using
                End Using
            Case Else
                Throw New InvalidOperationException("只支援 TXT、XLS、XLSX 檔案。")
        End Select
        Return result
    End Function
    Private Sub CheckWorkbookSize(path As String)
        Using archive = ZipFile.OpenRead(path)
            Dim total As Long = 0
            If archive.Entries.Count > 2000 Then Throw New InvalidOperationException("工作簿內容過多。")
            For Each entry In archive.Entries
                total += entry.Length
                If total > 100L * 1024L * 1024L Then Throw New InvalidOperationException("工作簿解壓後超過 100 MB，請分批匯入。")
            Next
        End Using
    End Sub
    Private Sub ReadText(reader As TextReader, result As BatchImportResult, maximum As Integer)
        Dim row As Integer = 0
        Do
            Dim line = reader.ReadLine()
            If line Is Nothing Then Exit Do
            row += 1
            If row > maximum + 1000 Then Throw New InvalidOperationException("文字列數過多，請分批匯入。")
            If Not String.IsNullOrWhiteSpace(line) Then AddSerial(result, line, "第 " & row.ToString() & " 列", maximum)
        Loop
    End Sub
    Private Sub AddSerial(result As BatchImportResult, value As String, location As String, maximum As Integer)
        Dim trimmed = value.Trim()
        If result.Serials.Count = 0 AndAlso Not result.HeaderSkipped AndAlso New String() {"SN", "SN_NO", "序號", "序号", "SN號", "SN号"}.Contains(trimmed, StringComparer.OrdinalIgnoreCase) Then
            result.HeaderSkipped = True
            Return
        End If
        Try
            trimmed = InputRules.RequiredText(trimmed, "SN", 100)
            If Not result.Seen.Add(trimmed) Then
                result.DuplicateCount += 1
            Else
                If result.Serials.Count >= maximum Then Throw New InvalidOperationException("有效 SN 超過單次上限，請分批匯入。")
                result.Serials.Add(trimmed)
            End If
        Catch ex As ArgumentException
            AddError(result, location & "：" & ex.Message)
        End Try
    End Sub
    Private Sub AddError(result As BatchImportResult, message As String)
        If result.Errors.Count < 100 Then result.Errors.Add(message)
    End Sub
End Module
