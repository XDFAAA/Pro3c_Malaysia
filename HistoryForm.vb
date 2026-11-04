Public Class HistoryForm
    Inherits Form
    Private ReadOnly repository As IScanRepository
    Private ReadOnly input As New TextBox With {.Dock = DockStyle.Fill}
    Private ReadOnly search As New Button With {.Text = "查詢", .Dock = DockStyle.Fill}
    Private ReadOnly status As New Label With {.Dock = DockStyle.Fill}
    Private ReadOnly grid As DataGridView = GridTools.CreateGrid()
    Private loading As Boolean
    Public Sub New(value As IScanRepository, sn As String)
        repository = value
        Text = "SN 已保存記錄查詢"
        Font = New Font("Microsoft JhengHei UI", 11.0F)
        ClientSize = New Size(1100, 550)
        StartPosition = FormStartPosition.CenterParent
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(20), .ColumnCount = 2, .RowCount = 3}
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        layout.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 120))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 40))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 40))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        input.Text = sn
        layout.Controls.Add(input, 0, 0)
        layout.Controls.Add(search, 1, 0)
        layout.Controls.Add(status, 0, 1)
        layout.SetColumnSpan(status, 2)
        GridTools.RecordColumns(grid)
        layout.Controls.Add(grid, 0, 2)
        layout.SetColumnSpan(grid, 2)
        Controls.Add(layout)
        AcceptButton = search
        AddHandler search.Click, AddressOf SearchClicked
        AddHandler Shown, Async Sub(sender, e)
                              If Not String.IsNullOrWhiteSpace(sn) Then Await QueryAsync()
                          End Sub
    End Sub
    Private Async Sub SearchClicked(sender As Object, e As EventArgs)
        Await QueryAsync()
    End Sub
    Private Async Function QueryAsync() As Task
        If loading Then Return
        loading = True
        search.Enabled = False
        Try
            Dim records = Await repository.GetHistoryAsync(input.Text)
            grid.DataSource = records
            status.Text = If(records.Count = 0, "查無已保存記錄。", "顯示最新 " & records.Count.ToString() & " 筆（最多 100 筆）；此查詢不增加本次成功筆數。")
        Catch ex As Exception
            status.Text = LoginForm.SafeMessage(ex)
            AppLog.Write("history-failed", Nothing, ex)
        Finally
            loading = False
            search.Enabled = True
        End Try
    End Function
    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If loading Then e.Cancel = True
        MyBase.OnFormClosing(e)
    End Sub
End Class
