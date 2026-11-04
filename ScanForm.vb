Imports System.ComponentModel

Public Class ScanForm
    Inherits Form
    Private ReadOnly repository As IScanRepository
    Private ReadOnly employee As EmployeeInfo
    Private ReadOnly clock As ScanClock
    Private ReadOnly options As AppOptions
    Private ReadOnly snInput As New TextBox()
    Private ReadOnly scanButton As New Button With {.Text = "加入掃描"}
    Private ReadOnly switchButton As New Button With {.Text = "切換工號"}
    Private ReadOnly pauseButton As New Button With {.Text = "暫停佇列", .AutoSize = True}
    Private ReadOnly retryButton As New Button With {.Text = "核對／重試本筆", .AutoSize = True}
    Private ReadOnly clearButton As New Button With {.Text = "清除待處理", .AutoSize = True}
    Private ReadOnly historyButton As New Button With {.Text = "查詢 SN 記錄", .AutoSize = True}
    Private ReadOnly refreshButton As New Button With {.Text = "更新資料庫數量", .AutoSize = True}
    Private ReadOnly statusLabel As New Label()
    Private ReadOnly currentLabel As New Label()
    Private ReadOnly countLabel As New Label()
    Private ReadOnly databaseLabel As New Label()
    Private ReadOnly queueLabel As New Label()
    Private ReadOnly grid As DataGridView = GridTools.CreateGrid()
    Private ReadOnly issueGrid As DataGridView = GridTools.CreateGrid()
    Private ReadOnly records As New BindingList(Of ScanRecord)()
    Private ReadOnly issues As New BindingList(Of ScanIssue)()
    Private ReadOnly queue As New Queue(Of ScanRequest)()
    Private ReadOnly queuedSerials As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly countedOperations As New HashSet(Of String)(StringComparer.Ordinal)
    Private ReadOnly refreshTimer As New Timer()
    Private ReadOnly statusTip As New ToolTip()
    Private current As ScanRequest
    Private processing As Boolean
    Private paused As Boolean
    Private uncertain As Boolean
    Private modalOpen As Boolean
    Private refreshing As Boolean
    Private switchRequested As Boolean
    Private isClosing As Boolean
    Private sessionSuccessCount As Long
    Private lastDatabaseCount As Long = -1
    Private summaryDirty As Boolean
    Private lastSummaryAttempt As DateTime = DateTime.MinValue

    Public ReadOnly Property SwitchEmployee As Boolean
        Get
            Return switchRequested
        End Get
    End Property
    Public Sub New(value As IScanRepository, user As EmployeeInfo, scanClock As ScanClock, settings As AppOptions)
        repository = value
        employee = user
        clock = scanClock
        options = settings
        Text = "SN 掃描記錄 — " & settings.SiteName
        Font = New Font("Microsoft JhengHei UI", 11.0F)
        ClientSize = New Size(1240, 790)
        MinimumSize = New Size(1080, 680)
        StartPosition = FormStartPosition.CenterScreen
        AutoScaleMode = AutoScaleMode.Dpi
        BackColor = Color.FromArgb(245, 247, 250)
        KeyPreview = True
        AllowDrop = True
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 8, .Padding = New Padding(22)}
        For Each height As Single In New Single() {56, 68, 52, 60, 42, 42, 32}
            layout.RowStyles.Add(New RowStyle(SizeType.Absolute, height))
        Next
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        Dim header As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 3}
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 330))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 120))
        header.Controls.Add(New Label With {.Text = "SN 掃描記錄", .Dock = DockStyle.Fill, .Font = New Font(Font.FontFamily, 22.0F, FontStyle.Bold)}, 0, 0)
        header.Controls.Add(New Label With {.Text = "登入工號：" & employee.DisplayText, .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleRight, .AutoEllipsis = True}, 1, 0)
        switchButton.Dock = DockStyle.Fill
        header.Controls.Add(switchButton, 2, 0)
        layout.Controls.Add(header, 0, 0)
        Dim inputRow As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 3, .Padding = New Padding(0, 10, 0, 8)}
        inputRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        inputRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        inputRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 140))
        inputRow.Controls.Add(New Label With {.Text = "掃描 SN" & Environment.NewLine & "雙擊可批次匯入", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft, .Font = New Font(Font.FontFamily, 9.0F)}, 0, 0)
        snInput.Dock = DockStyle.Fill
        snInput.Font = New Font("Consolas", 22.0F)
        snInput.AccessibleName = "掃描 SN（雙擊批次匯入）"
        snInput.AllowDrop = True
        inputRow.Controls.Add(snInput, 1, 0)
        scanButton.Dock = DockStyle.Fill
        scanButton.BackColor = Color.FromArgb(29, 78, 137)
        scanButton.ForeColor = Color.White
        scanButton.FlatStyle = FlatStyle.Flat
        inputRow.Controls.Add(scanButton, 2, 0)
        layout.Controls.Add(inputRow, 0, 1)
        currentLabel.Text = "機種：—    工令：—    實際站位：—"
        currentLabel.Dock = DockStyle.Fill
        currentLabel.TextAlign = ContentAlignment.MiddleLeft
        currentLabel.Font = New Font(Font.FontFamily, 13.0F, FontStyle.Bold)
        currentLabel.BackColor = Color.White
        currentLabel.Padding = New Padding(10, 0, 10, 0)
        currentLabel.AutoEllipsis = True
        layout.Controls.Add(currentLabel, 0, 2)
        statusLabel.Dock = DockStyle.Fill
        statusLabel.TextAlign = ContentAlignment.MiddleLeft
        statusLabel.Padding = New Padding(10, 0, 10, 0)
        layout.Controls.Add(statusLabel, 0, 3)
        Dim totals As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2}
        totals.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 45))
        totals.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 55))
        countLabel.Dock = DockStyle.Fill
        databaseLabel.Dock = DockStyle.Fill
        totals.Controls.Add(countLabel, 0, 0)
        totals.Controls.Add(databaseLabel, 1, 0)
        layout.Controls.Add(totals, 0, 4)
        Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .WrapContents = False}
        actions.Controls.AddRange(New Control() {pauseButton, retryButton, clearButton, historyButton, refreshButton})
        layout.Controls.Add(actions, 0, 5)
        queueLabel.Dock = DockStyle.Fill
        layout.Controls.Add(queueLabel, 0, 6)
        Dim tabs As New TabControl With {.Dock = DockStyle.Fill}
        Dim successTab As New TabPage("本次成功記錄")
        Dim issueTab As New TabPage("異常／待確認")
        GridTools.RecordColumns(grid)
        grid.DataSource = records
        GridTools.AddColumn(issueGrid, "SerialNumber", "SN", 140)
        GridTools.AddColumn(issueGrid, "ScanTime", "加入時間", 150)
        issueGrid.Columns("ScanTime").DefaultCellStyle.Format = "yyyy/MM/dd HH:mm:ss.fff"
        GridTools.AddColumn(issueGrid, "Message", "原因／處理方式", 400)
        GridTools.AddColumn(issueGrid, "OperationId", "操作編號", 190)
        issueGrid.DataSource = issues
        successTab.Controls.Add(grid)
        issueTab.Controls.Add(issueGrid)
        tabs.TabPages.AddRange(New TabPage() {successTab, issueTab})
        layout.Controls.Add(tabs, 0, 7)
        Controls.Add(layout)
        AcceptButton = scanButton
        refreshTimer.Interval = 1000
        AddHandler refreshTimer.Tick, Async Sub(sender, e)
                                          Dim elapsed = (DateTime.UtcNow - lastSummaryAttempt).TotalSeconds
                                          If elapsed >= options.RefreshSeconds OrElse (summaryDirty AndAlso elapsed >= 3) Then Await RefreshSummaryAsync()
                                      End Sub
        AddHandler Shown, Async Sub(sender, e)
                              FocusScanner()
                              Await RefreshSummaryAsync()
                              If Not isClosing Then refreshTimer.Start()
                          End Sub
        AddHandler Activated, Sub(sender, e) FocusScanner()
        AddHandler scanButton.Click, AddressOf ScanClicked
        AddHandler switchButton.Click, AddressOf SwitchClicked
        AddHandler pauseButton.Click, AddressOf PauseClicked
        AddHandler retryButton.Click, AddressOf RetryClicked
        AddHandler clearButton.Click, AddressOf ClearClicked
        AddHandler refreshButton.Click, Async Sub(sender, e) Await RefreshSummaryAsync()
        AddHandler historyButton.Click, AddressOf HistoryClicked
        AddHandler snInput.DoubleClick, Async Sub(sender, e) Await OpenBatchAsync(Nothing)
        AddHandler DragEnter, AddressOf FileDragEnter
        AddHandler DragDrop, AddressOf FileDragDrop
        AddHandler snInput.DragEnter, AddressOf FileDragEnter
        AddHandler snInput.DragDrop, AddressOf FileDragDrop
        ShowStatus("可掃描：按 Enter 加入；可連續掃描，也可拖入單欄 TXT／Excel。", False)
        databaseLabel.Text = "資料庫已插入記錄：讀取中（不同 SN）"
        UpdateControls()
    End Sub

    Private Async Sub ScanClicked(sender As Object, e As EventArgs)
        Try
            Dim sn = InputRules.RequiredText(snInput.Text, "SN", 100)
            EnqueueSerials(New List(Of String) From {sn})
            snInput.Clear()
            Await ProcessQueueAsync()
        Catch ex As Exception
            ShowStatus(If(TypeOf ex Is ArgumentException, ex.Message, LoginForm.SafeMessage(ex)), True)
            PlayResult(False)
        End Try
        FocusScanner()
    End Sub
    Private Function EnqueueSerials(serials As IEnumerable(Of String)) As Boolean
        Dim distinct As New HashSet(Of String)(StringComparer.Ordinal)
        Dim validated As New List(Of String)()
        For Each value In serials
            Dim sn = InputRules.RequiredText(value, "SN", 100)
            If distinct.Add(sn) AndAlso Not queuedSerials.Contains(sn) Then validated.Add(sn)
        Next
        If queue.Count + If(current Is Nothing, 0, 1) + validated.Count > options.QueueLimit Then Throw New InvalidOperationException("待處理數量超過上限，請等待佇列完成後再加入。")
        For Each sn In validated
            Dim request As New ScanRequest With {.SerialNumber = sn, .EmployeeNumber = employee.Number, .ScanTime = clock.Now()}
            queue.Enqueue(request)
            queuedSerials.Add(sn)
        Next
        If validated.Count = 0 Then ShowStatus("此 SN 已在處理或等待佇列中，未重複加入。", True)
        UpdateControls()
        Return validated.Count > 0
    End Function
    Private Async Function ProcessQueueAsync() As Task
        If processing OrElse paused OrElse isClosing Then Return
        processing = True
        UpdateControls()
        Try
            While Not paused AndAlso (current IsNot Nothing OrElse queue.Count > 0)
                If current Is Nothing Then current = queue.Dequeue()
                Dim request = current
                ShowStatus("處理中：" & request.SerialNumber & "；掃描框可繼續接收下一筆。", False)
                UpdateControls()
                Try
                    Dim record = Await repository.SaveScanAsync(request)
                    summaryDirty = True
                    If countedOperations.Add(request.OperationId) Then
                        sessionSuccessCount += 1
                        records.Insert(0, record)
                        While records.Count > options.VisibleRecordLimit
                            countedOperations.Remove(records(records.Count - 1).OperationId)
                            records.RemoveAt(records.Count - 1)
                        End While
                    End If
                    RemoveIssue(request.OperationId)
                    currentLabel.Text = "機種：" & record.Model & "    工令：" & record.WorkOrder & "    實際站位：" & record.ActualStation & "（" & record.Station & "）"
                    statusTip.SetToolTip(currentLabel, currentLabel.Text)
                    ShowStatus(If(record.Recovered, "已核對保存成功：", "已儲存：") & record.SerialNumber & "　" & record.ScanTime.ToString("yyyy/MM/dd HH:mm:ss.fff"), False)
                    PlayResult(True)
                    queuedSerials.Remove(request.SerialNumber)
                    current = Nothing
                    uncertain = False
                Catch ex As Exception
                    Dim failure = TryCast(ex, ScanFailureException)
                    Dim message = If(TypeOf ex Is ArgumentException, ex.Message, LoginForm.SafeMessage(ex))
                    AddIssue(request, message)
                    AppLog.Write("scan-failed", request, ex)
                    ShowStatus(request.SerialNumber & "：" & message, True)
                    currentLabel.Text = "機種：—    工令：—    實際站位：—"
                    PlayResult(False)
                    If failure IsNot Nothing AndAlso failure.PauseQueue Then
                        paused = True
                        uncertain = failure.Uncertain
                    Else
                        queuedSerials.Remove(request.SerialNumber)
                        current = Nothing
                        If queue.Count = 0 AndAlso snInput.Text.Length = 0 Then
                            snInput.Text = request.SerialNumber
                            snInput.SelectAll()
                        End If
                    End If
                End Try
            End While
        Finally
            processing = False
            UpdateControls()
            FocusScanner()
        End Try
        If queue.Count = 0 AndAlso current Is Nothing AndAlso summaryDirty AndAlso (DateTime.UtcNow - lastSummaryAttempt).TotalSeconds >= 3 Then Await RefreshSummaryAsync()
    End Function
    Private Sub AddIssue(request As ScanRequest, message As String)
        RemoveIssue(request.OperationId)
        issues.Insert(0, New ScanIssue With {.SerialNumber = request.SerialNumber, .ScanTime = request.ScanTime, .Message = message, .OperationId = request.OperationId})
        While issues.Count > 500
            issues.RemoveAt(issues.Count - 1)
        End While
    End Sub
    Private Sub RemoveIssue(operationId As String)
        For index As Integer = issues.Count - 1 To 0 Step -1
            If issues(index).OperationId = operationId Then issues.RemoveAt(index)
        Next
    End Sub
    Private Async Sub RetryClicked(sender As Object, e As EventArgs)
        If processing OrElse current Is Nothing Then Return
        paused = False
        Await ProcessQueueAsync()
    End Sub
    Private Async Sub PauseClicked(sender As Object, e As EventArgs)
        If paused AndAlso current IsNot Nothing Then
            ShowStatus("本筆尚未完成，請先按「核對／重試本筆」。", True)
            Return
        End If
        paused = Not paused
        UpdateControls()
        If paused Then
            ShowStatus("佇列將於目前這筆完成後暫停；新 SN 仍可加入等待。", False)
        Else
            Await ProcessQueueAsync()
        End If
    End Sub
    Private Sub ClearClicked(sender As Object, e As EventArgs)
        If processing Then Return
        If uncertain Then
            ShowStatus("目前這筆保存結果未確認，請先核對；不可清除，以免遺失處理依據。", True)
            Return
        End If
        modalOpen = True
        Try
            If MessageBox.Show(Me, "確定清除尚未處理的 SN？已保存資料不會變更。", "清除待處理", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
            queue.Clear()
            queuedSerials.Clear()
            current = Nothing
            paused = False
            ShowStatus("待處理佇列已清除，可繼續掃描。", False)
            UpdateControls()
        Finally
            modalOpen = False
            FocusScanner()
        End Try
    End Sub
    Private Async Function RefreshSummaryAsync() As Task
        If refreshing OrElse isClosing Then Return
        refreshing = True
        summaryDirty = False
        lastSummaryAttempt = DateTime.UtcNow
        refreshButton.Enabled = False
        Try
            Dim summary = Await repository.GetSummaryAsync()
            If isClosing Then Return
            lastDatabaseCount = summary.DistinctSnCount
            clock.Synchronize(summary.ServerTime)
            databaseLabel.ForeColor = Color.FromArgb(18, 105, 65)
            databaseLabel.Text = "資料庫已插入記錄：" & lastDatabaseCount.ToString("N0") & " 個 SN　更新 " & summary.ServerTime.ToString("HH:mm:ss")
            statusTip.SetToolTip(databaseLabel, "全表 DISTINCT sn_no 數量；與本次登入成功筆數分開統計。")
        Catch ex As Exception
            If Not isClosing Then
                databaseLabel.ForeColor = Color.Firebrick
                databaseLabel.Text = "資料庫已插入記錄：" & If(lastDatabaseCount < 0, "讀取失敗", lastDatabaseCount.ToString("N0") & " 個 SN（尚未更新）")
                statusTip.SetToolTip(databaseLabel, LoginForm.SafeMessage(ex))
            End If
            AppLog.Write("summary-failed", Nothing, ex)
        Finally
            refreshing = False
            If Not isClosing Then refreshButton.Enabled = True
        End Try
    End Function
    Private Async Function OpenBatchAsync(filePath As String) As Task
        If modalOpen Then Return
        modalOpen = True
        Try
            Dim remaining = options.QueueLimit - queue.Count - If(current Is Nothing, 0, 1)
            If remaining <= 0 Then Throw New InvalidOperationException("等待佇列已滿，請完成部分掃描後再匯入。")
            Using dialog As New BatchImportForm(remaining, filePath, If(filePath Is Nothing, snInput.Text, ""))
                If dialog.ShowDialog(Me) = DialogResult.OK Then
                    EnqueueSerials(dialog.ImportResult.Serials)
                    If filePath Is Nothing Then snInput.Clear()
                End If
            End Using
        Catch ex As Exception
            ShowStatus(LoginForm.SafeMessage(ex), True)
        Finally
            modalOpen = False
            FocusScanner()
        End Try
        Await ProcessQueueAsync()
    End Function
    Private Sub FileDragEnter(sender As Object, e As DragEventArgs)
        e.Effect = If(Not modalOpen AndAlso BatchImportForm.IsSupportedDrop(e.Data), DragDropEffects.Copy, DragDropEffects.None)
    End Sub
    Private Async Sub FileDragDrop(sender As Object, e As DragEventArgs)
        If Not modalOpen AndAlso BatchImportForm.IsSupportedDrop(e.Data) Then Await OpenBatchAsync(DirectCast(e.Data.GetData(DataFormats.FileDrop), String())(0))
    End Sub
    Private Sub HistoryClicked(sender As Object, e As EventArgs)
        modalOpen = True
        Try
            Using history As New HistoryForm(repository, snInput.Text.Trim())
                history.ShowDialog(Me)
            End Using
        Finally
            modalOpen = False
            FocusScanner()
        End Try
    End Sub
    Private Sub SwitchClicked(sender As Object, e As EventArgs)
        If processing OrElse current IsNot Nothing OrElse queue.Count > 0 Then Return
        switchRequested = True
        Close()
    End Sub
    Private Sub UpdateControls()
        countLabel.Text = "本次登入已成功記錄：" & sessionSuccessCount.ToString("N0") & " 筆"
        queueLabel.Text = If(paused, "已暫停", If(processing, "處理中", "可掃描")) & "　等待：" & queue.Count.ToString() & "　異常／待確認：" & issues.Count.ToString() & "　清單顯示最近 " & options.VisibleRecordLimit.ToString() & " 筆"
        switchButton.Enabled = Not processing AndAlso current Is Nothing AndAlso queue.Count = 0
        retryButton.Enabled = Not processing AndAlso current IsNot Nothing
        clearButton.Enabled = Not processing AndAlso (current IsNot Nothing OrElse queue.Count > 0)
        pauseButton.Text = If(paused, "繼續佇列", "暫停佇列")
    End Sub
    Private Sub ShowStatus(message As String, errorState As Boolean)
        statusLabel.ForeColor = If(errorState, Color.Firebrick, Color.FromArgb(18, 105, 65))
        statusLabel.BackColor = If(errorState, Color.FromArgb(255, 237, 237), Color.FromArgb(235, 247, 240))
        statusLabel.Text = message
        statusTip.SetToolTip(statusLabel, message)
    End Sub
    Private Shared Sub PlayResult(success As Boolean)
        Try
            If success Then
                System.Media.SystemSounds.Asterisk.Play()
            Else
                System.Media.SystemSounds.Exclamation.Play()
            End If
        Catch
        End Try
    End Sub
    Private Sub FocusScanner()
        If Not modalOpen AndAlso Not isClosing AndAlso Not IsDisposed Then snInput.Focus()
    End Sub
    Protected Overrides Sub OnKeyPress(e As KeyPressEventArgs)
        If Not modalOpen AndAlso Not snInput.Focused AndAlso Not Char.IsControl(e.KeyChar) Then
            snInput.AppendText(e.KeyChar.ToString())
            snInput.Focus()
            e.Handled = True
        End If
        MyBase.OnKeyPress(e)
    End Sub
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If keyData = Keys.Enter AndAlso Not modalOpen Then
            ScanClicked(Me, EventArgs.Empty)
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function
    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If processing OrElse current IsNot Nothing OrElse queue.Count > 0 Then
            e.Cancel = True
            ShowStatus("尚有處理中、待確認或等待的 SN，請先完成或清除待處理佇列。", True)
        Else
            isClosing = True
            refreshTimer.Stop()
        End If
        MyBase.OnFormClosing(e)
    End Sub
    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            refreshTimer.Dispose()
            statusTip.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
