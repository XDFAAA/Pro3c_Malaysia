Public Class BatchImportForm
    Inherits Form
    Private ReadOnly input As New TextBox With {.Multiline = True, .ScrollBars = ScrollBars.Both, .WordWrap = False, .Dock = DockStyle.Fill, .AcceptsReturn = True, .MaxLength = 0}
    Private ReadOnly summary As New Label With {.Dock = DockStyle.Fill}
    Private ReadOnly details As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Dock = DockStyle.Fill}
    Private ReadOnly analyzeButton As New Button With {.Text = "檢查貼上內容", .AutoSize = True}
    Private ReadOnly fileButton As New Button With {.Text = "選擇 TXT／Excel", .AutoSize = True}
    Private ReadOnly addButton As New Button With {.Text = "加入掃描佇列", .AutoSize = True, .Enabled = False}
    Private ReadOnly maximum As Integer
    Private result As BatchImportResult
    Private loading As Boolean
    Public ReadOnly Property ImportResult As BatchImportResult
        Get
            Return result
        End Get
    End Property
    Public Sub New(limit As Integer, Optional filePath As String = Nothing, Optional initialText As String = "")
        maximum = limit
        Text = "批次掃描 SN"
        Font = New Font("Microsoft JhengHei UI", 11.0F)
        ClientSize = New Size(760, 620)
        MinimumSize = New Size(650, 540)
        StartPosition = FormStartPosition.CenterParent
        AllowDrop = True
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(20), .RowCount = 5, .ColumnCount = 1}
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 52))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 65))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 48))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 35))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 45))
        layout.Controls.Add(New Label With {.Text = "每行一個 SN；Excel 僅允許一個非空白工作表及單欄文字格式 SN。" & Environment.NewLine & "可直接拖入 TXT、XLS、XLSX；內容檢查通過後才會加入佇列。", .Dock = DockStyle.Fill}, 0, 0)
        input.Text = initialText
        input.Font = New Font("Consolas", 12.0F)
        layout.Controls.Add(input, 0, 1)
        layout.Controls.Add(summary, 0, 2)
        layout.Controls.Add(details, 0, 3)
        Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Fill}
        actions.Controls.AddRange(New Control() {analyzeButton, fileButton, addButton})
        layout.Controls.Add(actions, 0, 4)
        Controls.Add(layout)
        AddHandler analyzeButton.Click, Sub(sender, e) AnalyzeText()
        AddHandler fileButton.Click, AddressOf SelectFile
        AddHandler addButton.Click, Sub(sender, e)
                                        If Not loading AndAlso result IsNot Nothing AndAlso result.Errors.Count = 0 AndAlso result.Serials.Count > 0 Then DialogResult = DialogResult.OK
                                    End Sub
        AddHandler input.TextChanged, Sub(sender, e)
                                          result = Nothing
                                          addButton.Enabled = False
                                      End Sub
        AddHandler DragEnter, AddressOf FileDragEnter
        AddHandler DragDrop, AddressOf FileDragDrop
        input.AllowDrop = True
        AddHandler input.DragEnter, AddressOf FileDragEnter
        AddHandler input.DragDrop, AddressOf FileDragDrop
        AddHandler Shown, Async Sub(sender, e)
                              If filePath IsNot Nothing Then Await LoadFileAsync(filePath)
                          End Sub
        summary.Text = "可加入上限：" & maximum.ToString() & " 個 SN。"
    End Sub
    Private Sub AnalyzeText()
        Try
            ShowResult(BatchImporter.FromText(input.Text, maximum))
        Catch ex As Exception
            ShowFailure(ex)
        End Try
    End Sub
    Private Async Sub SelectFile(sender As Object, e As EventArgs)
        Using dialog As New OpenFileDialog With {.Filter = "SN 檔案|*.txt;*.xls;*.xlsx", .Multiselect = False}
            If dialog.ShowDialog(Me) = DialogResult.OK Then Await LoadFileAsync(dialog.FileName)
        End Using
    End Sub
    Private Async Function LoadFileAsync(path As String) As Task
        If loading Then Return
        loading = True
        analyzeButton.Enabled = False
        fileButton.Enabled = False
        input.ReadOnly = True
        addButton.Enabled = False
        summary.Text = "正在讀取檔案……"
        Try
            Dim parsed = Await Task.Run(Function() BatchImporter.FromFile(path, maximum))
            input.Text = String.Join(Environment.NewLine, parsed.Serials)
            ShowResult(parsed)
        Catch ex As Exception
            ShowFailure(ex)
        Finally
            loading = False
            analyzeButton.Enabled = True
            fileButton.Enabled = True
            input.ReadOnly = False
        End Try
    End Function
    Private Sub ShowResult(parsed As BatchImportResult)
        result = parsed
        summary.Text = "來源：" & parsed.SourceName & "　格式通過：" & parsed.Serials.Count.ToString() & "　批內重複：" & parsed.DuplicateCount.ToString() & If(parsed.HeaderSkipped, "　已略過標題列", "")
        details.Text = If(parsed.Errors.Count = 0, "檢查通過。加入後將逐筆查詢 WIP、驗證工號並儲存；資料庫既有記錄仍會攔截重複。", "以下內容未通過，尚未加入任何 SN。請修正原檔重新匯入，或調整貼上內容後重新檢查：" & Environment.NewLine & String.Join(Environment.NewLine, parsed.Errors))
        addButton.Enabled = parsed.Errors.Count = 0 AndAlso parsed.Serials.Count > 0
    End Sub
    Private Sub ShowFailure(ex As Exception)
        result = Nothing
        addButton.Enabled = False
        summary.Text = "匯入失敗，未加入任何 SN。"
        If TypeOf ex Is IO.IOException Then
            details.Text = "無法讀取檔案，請確認檔案未被占用且具有讀取權限。"
        ElseIf TypeOf ex Is InvalidOperationException Then
            details.Text = ex.Message
        Else
            details.Text = "檔案格式無法辨識、已損壞或受密碼保護，請另存為支援的格式後重試。"
        End If
        AppLog.Write("import-failed", Nothing, ex)
    End Sub
    Public Shared Function IsSupportedDrop(data As IDataObject) As Boolean
        If Not data.GetDataPresent(DataFormats.FileDrop) Then Return False
        Dim files = TryCast(data.GetData(DataFormats.FileDrop), String())
        Return files IsNot Nothing AndAlso files.Length = 1 AndAlso New String() {".txt", ".xls", ".xlsx"}.Contains(IO.Path.GetExtension(files(0)).ToLowerInvariant())
    End Function
    Private Sub FileDragEnter(sender As Object, e As DragEventArgs)
        e.Effect = If(Not loading AndAlso IsSupportedDrop(e.Data), DragDropEffects.Copy, DragDropEffects.None)
    End Sub
    Private Async Sub FileDragDrop(sender As Object, e As DragEventArgs)
        If Not loading AndAlso IsSupportedDrop(e.Data) Then Await LoadFileAsync(DirectCast(e.Data.GetData(DataFormats.FileDrop), String())(0))
    End Sub
    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If loading Then e.Cancel = True
        MyBase.OnFormClosing(e)
    End Sub
End Class
