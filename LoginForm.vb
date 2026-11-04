Public Class LoginForm
    Inherits Form
    Private ReadOnly repository As IScanRepository
    Private ReadOnly employeeInput As New TextBox()
    Private ReadOnly loginButton As New Button()
    Private ReadOnly statusLabel As New Label()
    Private ReadOnly clockValue As New ScanClock()
    Private ready As Boolean
    Private busy As Boolean
    Private loginEmployee As EmployeeInfo
    Public ReadOnly Property LoginUser As EmployeeInfo
        Get
            Return loginEmployee
        End Get
    End Property
    Public ReadOnly Property Clock As ScanClock
        Get
            Return clockValue
        End Get
    End Property
    Public Sub New(value As IScanRepository, settings As AppOptions)
        repository = value
        Text = "SN 掃描記錄 — 工號登入"
        Font = New Font("Microsoft JhengHei UI", 11.0F)
        ClientSize = New Size(520, 430)
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterScreen
        AutoScaleMode = AutoScaleMode.Dpi
        BackColor = Color.FromArgb(245, 247, 250)
        Dim layout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(30), .ColumnCount = 1, .RowCount = 7}
        For Each height As Single In New Single() {48, 32, 32, 52, 20, 48}
            layout.RowStyles.Add(New RowStyle(SizeType.Absolute, height))
        Next
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        layout.Controls.Add(New Label With {.Text = "SN 掃描記錄", .Dock = DockStyle.Fill, .Font = New Font(Font.FontFamily, 20.0F, FontStyle.Bold)}, 0, 0)
        layout.Controls.Add(New Label With {.Text = settings.SiteName & "　v" & Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3), .Dock = DockStyle.Fill}, 0, 1)
        layout.Controls.Add(New Label With {.Text = "請輸入或掃描工號", .Dock = DockStyle.Fill}, 0, 2)
        employeeInput.Dock = DockStyle.Fill
        employeeInput.Font = New Font(Font.FontFamily, 18.0F)
        employeeInput.AccessibleName = "工號"
        layout.Controls.Add(employeeInput, 0, 3)
        loginButton.Text = "登入"
        loginButton.Dock = DockStyle.Fill
        loginButton.BackColor = Color.FromArgb(29, 78, 137)
        loginButton.ForeColor = Color.White
        loginButton.FlatStyle = FlatStyle.Flat
        layout.Controls.Add(loginButton, 0, 5)
        statusLabel.Text = "正在檢查連線、資料表、權限及伺服器時間……"
        statusLabel.Dock = DockStyle.Fill
        statusLabel.Padding = New Padding(0, 10, 0, 0)
        layout.Controls.Add(statusLabel, 0, 6)
        Controls.Add(layout)
        AcceptButton = loginButton
        AddHandler loginButton.Click, AddressOf LoginClicked
        AddHandler Shown, Async Sub(sender, e) Await CheckStartupAsync()
        AddHandler Activated, Sub(sender, e)
                                  If Not busy Then employeeInput.Focus()
                              End Sub
    End Sub
    Private Async Function CheckStartupAsync() As Task
        If busy Then Return
        SetBusy(True)
        Try
            Dim info = Await repository.InitializeAsync()
            clockValue.Synchronize(info.ServerTime)
            ready = True
            statusLabel.ForeColor = Color.FromArgb(18, 105, 65)
            statusLabel.Text = "連線與結構檢查通過，掃描時間已校準。請輸入工號。"
            AppLog.Write("startup-ok", Nothing)
        Catch ex As Exception
            ready = False
            statusLabel.ForeColor = Color.Firebrick
            statusLabel.Text = SafeMessage(ex)
            AppLog.Write("startup-failed", Nothing, ex)
        Finally
            SetBusy(False)
            loginButton.Text = If(ready, "登入", "重新檢查")
            employeeInput.Focus()
        End Try
    End Function
    Private Async Sub LoginClicked(sender As Object, e As EventArgs)
        If busy Then Return
        If Not ready Then
            Await CheckStartupAsync()
            Return
        End If
        SetBusy(True)
        Try
            Dim employee = InputRules.RequiredText(employeeInput.Text, "工號", 50)
            Dim found = Await repository.GetEmployeeAsync(employee)
            If found Is Nothing Then
                statusLabel.ForeColor = Color.Firebrick
                statusLabel.Text = "工號不存在或已停用，請確認後重新輸入。"
                Return
            End If
            loginEmployee = found
            DialogResult = DialogResult.OK
        Catch ex As Exception
            statusLabel.ForeColor = Color.Firebrick
            statusLabel.Text = SafeMessage(ex)
            AppLog.Write("login-failed", Nothing, ex)
        Finally
            SetBusy(False)
            If DialogResult <> DialogResult.OK Then
                employeeInput.SelectAll()
                employeeInput.Focus()
            End If
        End Try
    End Sub
    Public Shared Function SafeMessage(ex As Exception) As String
        If TypeOf ex Is InputValidationException Then Return ex.Message
        If TypeOf ex Is ArgumentException AndAlso Not TypeOf ex Is ArgumentNullException Then Return "輸入或設定格式不正確，請確認內容。"
        If TypeOf ex Is InvalidOperationException Then Return ex.Message
        Return "操作未完成，請聯絡管理人員並提供日誌時間。"
    End Function
    Private Sub SetBusy(value As Boolean)
        busy = value
        employeeInput.Enabled = Not value
        loginButton.Enabled = Not value
        UseWaitCursor = value
        If value Then
            statusLabel.ForeColor = Color.DimGray
            statusLabel.Text = If(ready, "正在驗證工號……", "正在檢查連線、資料表與權限……")
        End If
    End Sub
    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If busy AndAlso DialogResult <> DialogResult.OK Then e.Cancel = True
        MyBase.OnFormClosing(e)
    End Sub
End Class
