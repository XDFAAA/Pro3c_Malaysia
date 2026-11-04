Public Module GridTools
    Public Function CreateGrid() As DataGridView
        Return New DataGridView With {.Dock = DockStyle.Fill, .AutoGenerateColumns = False, .AllowUserToAddRows = False, .AllowUserToDeleteRows = False,
            .ReadOnly = True, .RowHeadersVisible = False, .SelectionMode = DataGridViewSelectionMode.FullRowSelect, .BackgroundColor = Color.White,
            .BorderStyle = BorderStyle.None, .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, .TabStop = False}
    End Function
    Public Sub AddColumn(grid As DataGridView, propertyName As String, title As String, weight As Single)
        grid.Columns.Add(New DataGridViewTextBoxColumn With {.Name = propertyName, .DataPropertyName = propertyName, .HeaderText = title, .FillWeight = weight, .SortMode = DataGridViewColumnSortMode.NotSortable})
    End Sub
    Public Sub RecordColumns(grid As DataGridView)
        AddColumn(grid, "SerialNumber", "SN", 170)
        AddColumn(grid, "Model", "機種", 120)
        AddColumn(grid, "WorkOrder", "工令", 110)
        AddColumn(grid, "Station", "WIP 站位原值", 90)
        AddColumn(grid, "ScanTime", "掃描時間", 165)
        grid.Columns("ScanTime").DefaultCellStyle.Format = "yyyy/MM/dd HH:mm:ss.fff"
        AddColumn(grid, "EmployeeNumber", "工號", 80)
        AddColumn(grid, "RecordIpDisplay", "記錄 IP", 110)
        grid.RowTemplate.Height = 32
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(241, 245, 249)
    End Sub
End Module
