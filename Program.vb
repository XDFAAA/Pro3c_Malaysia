Imports System.Configuration

Friend Module Program
    <STAThread>
    Public Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        Dim setting As ConnectionStringSettings
        Dim options As AppOptions
        Try
            setting = ConfigurationManager.ConnectionStrings("MainDb")
            options = AppOptions.Load()
        Catch ex As Exception
            AppLog.Write("configuration-failed", Nothing, ex)
            MessageBox.Show("設定檔無法讀取，請聯絡管理人員核對設定與日誌。", "設定錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return
        End Try
        If setting Is Nothing OrElse String.IsNullOrWhiteSpace(setting.ConnectionString) Then
            MessageBox.Show("請先設定 TempSN_Collector.exe.config 的 MainDb 資料庫連線。", "連線設定", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Dim repository As New ScanRepository(setting.ConnectionString, options)
        Do
            Dim employee As EmployeeInfo
            Dim clock As ScanClock
            Using login As New LoginForm(repository, options)
                If login.ShowDialog() <> DialogResult.OK Then Exit Do
                employee = login.LoginUser
                clock = login.Clock
            End Using
            Using scan As New ScanForm(repository, employee, clock, options)
                Application.Run(scan)
                If Not scan.SwitchEmployee Then Exit Do
            End Using
        Loop
    End Sub
End Module
