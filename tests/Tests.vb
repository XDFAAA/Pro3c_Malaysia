Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Reflection
Imports System.Text
Imports Microsoft.VisualBasic
Imports TempSNCollector

Friend Module Tests
    Private passed As Integer
    Private ReadOnly Output As String = AppDomain.CurrentDomain.BaseDirectory
    <STAThread>
    Public Sub Main()
        Try
            Dim arguments = Environment.GetCommandLineArgs()
            If arguments.Length = 3 AndAlso arguments(1) = "--read-only-startup" Then
                ReadOnlyStartup(arguments(2))
                Return
            End If
            Application.EnableVisualStyles()
            Application.SetCompatibleTextRenderingDefault(False)
            AppLog.RootDirectory = Path.Combine(Output, "test-logs")
            TestInputAndClock()
            TestRecordedIp()
            TestImports()
            TestLogin()
            TestQueueAndTotals()
            TestRecoveryAndBatchDialog()
            TestCapacityAndRestart()
            TestBatchModalIntegration()
            TestScannerFocus()
            TestSourceParameterBinding()
            TestSafeLogs()
            Console.WriteLine("PASS: " & passed.ToString() & " checks; real file parsers + WinForms; database simulated.")
        Catch ex As Exception
            Console.Error.WriteLine(ex.ToString())
            Environment.ExitCode = 1
        End Try
    End Sub
    Private Sub Check(condition As Boolean, description As String)
        If Not condition Then Throw New Exception("FAIL: " & description)
        passed += 1
    End Sub
    Private Sub Reject(action As Action, description As String)
        Try
            action()
        Catch ex As ArgumentException
            Check(True, description)
            Return
        Catch ex As InvalidOperationException
            Check(True, description)
            Return
        End Try
        Throw New Exception("FAIL: expected rejection: " & description)
    End Sub
    Private Function Field(Of T)(form As Form, name As String) As T
        Return DirectCast(form.GetType().GetField(name, BindingFlags.NonPublic Or BindingFlags.Instance).GetValue(form), T)
    End Function
    Private Function Invoke(form As Form, name As String, ParamArray args As Object()) As Object
        Return form.GetType().GetMethod(name, BindingFlags.NonPublic Or BindingFlags.Instance).Invoke(form, args)
    End Function
    Private Sub Click(form As Form, handler As String)
        Invoke(form, handler, form, EventArgs.Empty)
        Application.DoEvents()
    End Sub
    Private Sub PumpUntil(condition As Func(Of Boolean), description As String)
        Dim watch = Stopwatch.StartNew()
        Do While Not condition() AndAlso watch.ElapsedMilliseconds < 5000
            Application.DoEvents()
            Threading.Thread.Sleep(2)
        Loop
        Check(condition(), description)
    End Sub
    Private Sub Prepare(form As Form)
        form.ShowInTaskbar = False
        form.StartPosition = FormStartPosition.Manual
        form.Location = New Point(-30000, -30000)
        form.Show()
        Application.DoEvents()
    End Sub
    Private Sub Screenshot(form As Form, name As String)
        Dim directory = Path.Combine(Output, "previews")
        IO.Directory.CreateDirectory(directory)
        Using bitmap As New Bitmap(form.Width, form.Height)
            form.DrawToBitmap(bitmap, New Rectangle(Point.Empty, bitmap.Size))
            bitmap.Save(Path.Combine(directory, name), Imaging.ImageFormat.Png)
        End Using
    End Sub
    Private Function Clock() As ScanClock
        Dim value As New ScanClock()
        value.Synchronize(New DateTime(2026, 11, 1, 15, 0, 0))
        Return value
    End Function
    Private Function User() As EmployeeInfo
        Return New EmployeeInfo With {.Number = "E001", .Name = "測試員工"}
    End Function
    Private Function Rows(form As ScanForm) As BindingList(Of ScanRecord)
        Return DirectCast(Field(Of DataGridView)(form, "grid").DataSource, BindingList(Of ScanRecord))
    End Function
    Private Sub Submit(form As ScanForm, sn As String)
        Field(Of TextBox)(form, "snInput").Text = sn
        Click(form, "ScanClicked")
    End Sub
    Private Sub TestInputAndClock()
        Check(InputRules.RequiredText(" SN001 ", "SN", 100) = "SN001", "trim input")
        For Each raw In New String() {"", "  ", New String("X"c, 101), "SN" & vbTab & "001", "SN" & vbLf & "001"}
            Reject(Sub() InputRules.RequiredText(raw, "SN", 100), "invalid input rejected")
        Next
        Check(InputRules.StationKey("PLFSG") = "PLFS", "strip one status from five-character WIP")
        Check(InputRules.StationKey("PLFSF") = "PLFS", "different status same actual station")
        Check(InputRules.StationKey("PLFS") = "PLFS", "four-character station unchanged")
        Check(InputRules.StationKey("LONGER") = "LONGER", "other lengths preserved")
        Dim repository As New ScanRepository("intentionally invalid")
        Reject(Sub() repository.SaveScanAsync(New ScanRequest With {.SerialNumber = "", .EmployeeNumber = "E001"}).GetAwaiter().GetResult(), "invalid SN rejected before connection")
        Reject(Sub() repository.GetEmployeeAsync("").GetAwaiter().GetResult(), "invalid employee rejected before connection")
        Dim clockValue = Clock()
        Check(clockValue.IsSynchronized, "server clock synchronized")
        Check(Math.Abs((clockValue.Now() - New DateTime(2026, 11, 1, 15, 0, 0)).TotalSeconds) < 2, "server clock independent from local date")
        Dim first = clockValue.Now()
        Check(clockValue.Now() >= first, "monotonic elapsed clock")
    End Sub
    Private Sub TestImports()
        Check(New AppOptions().QueueLimit = 50000, "default queue accepts large SN batches")
        Check(AppOptions.Load().QueueLimit = 50000, "missing QueueLimit setting defaults to 50000")
        Dim text = BatchImporter.FromText("SN" & vbCrLf & "  000001  " & vbCrLf & "SN002" & vbCrLf & "SN002" & vbCrLf & "sn002" & vbCrLf, 100)
        Check(text.HeaderSkipped, "header recognized")
        Check(text.Serials.SequenceEqual(New String() {"000001", "SN002", "sn002"}), "leading zero and case preserved")
        Check(text.DuplicateCount = 1, "exact batch duplicate removed")
        Check(BatchImporter.FromText("A" & vbTab & "B", 10).Errors.Count = 1, "tab-separated multi-column text rejected")
        Reject(Sub() BatchImporter.FromText("A" & vbLf & "B", 1), "batch limit enforced")
        Dim large = BatchImporter.FromText(String.Join(vbLf, Enumerable.Range(1, 30000).Select(Function(n) "SN" & n.ToString("D6"))), New AppOptions().QueueLimit)
        Check(large.Serials.Count = 30000, "30000-line import")
        Dim fixtures = Path.Combine(Output, "fixtures")
        Directory.CreateDirectory(fixtures)
        Dim largeWorkbook = Path.Combine(fixtures, "large.xlsx")
        WriteWorkbook(largeWorkbook, Enumerable.Range(1, 30000).Select(Function(n) New Object() {n.ToString("D8")}).ToList())
        Dim largeExcel = BatchImporter.FromFile(largeWorkbook, New AppOptions().QueueLimit)
        Check(largeExcel.Errors.Count = 0 AndAlso largeExcel.Serials.Count = 30000 AndAlso largeExcel.Serials(0) = "00000001" AndAlso largeExcel.Serials(29999) = "00030000", "30000-row XLSX imports without truncation and preserves leading zero")
        Dim utf8 = Path.Combine(fixtures, "single.txt")
        File.WriteAllText(utf8, "SN" & vbLf & "000123" & vbLf & "測試SN", New UTF8Encoding(False))
        Check(BatchImporter.FromFile(utf8, 100).Serials(0) = "000123", "UTF8 TXT preserves leading zero")
        Check(BatchImporter.FromFile(utf8, 100).Serials(1) = "測試SN", "UTF8 TXT Unicode")
        Dim utf16 = Path.Combine(fixtures, "unicode.txt")
        File.WriteAllText(utf16, "SN" & vbCrLf & "000456", Encoding.Unicode)
        Check(BatchImporter.FromFile(utf16, 100).Serials(0) = "000456", "UTF16 BOM TXT")
        Dim broken = Path.Combine(fixtures, "badencoding.txt")
        File.WriteAllBytes(broken, New Byte() {&HFF, &HFE, &HFF})
        Dim csv = Path.Combine(fixtures, "notallowed.csv")
        File.WriteAllText(csv, "SN1")
        Reject(Sub() BatchImporter.FromFile(csv, 100), "unsupported extension rejected")
        Dim xlsx = Path.Combine(fixtures, "single.xlsx")
        WriteWorkbook(xlsx, New List(Of Object()) From {New Object() {"SN"}, New Object() {"000123"}, New Object() {"ABCDEFG123456789012345"}, New Object() {"000123"}})
        Dim parsed = BatchImporter.FromFile(xlsx, 100)
        Check(parsed.Errors.Count = 0 AndAlso parsed.Serials.Count = 2, "real XLSX parsed")
        Check(parsed.Serials(0) = "000123", "XLSX leading zeros preserved")
        Check(parsed.Serials(1) = "ABCDEFG123456789012345", "XLSX long text preserved")
        Check(parsed.DuplicateCount = 1, "XLSX duplicate identified")
        Dim multiple = Path.Combine(fixtures, "multiple.xlsx")
        WriteWorkbook(multiple, New List(Of Object()) From {New Object() {"SN001", "EXTRA"}})
        Check(BatchImporter.FromFile(multiple, 100).Errors.Count > 0, "XLSX second column rejected")
        Dim shifted = Path.Combine(fixtures, "shifted.xlsx")
        WriteWorkbook(shifted, New List(Of Object()) From {New Object() {"SN001"}, New Object() {Nothing, "SN002"}})
        Check(BatchImporter.FromFile(shifted, 100).Errors.Count > 0, "shifted Excel column rejected")
        Dim numeric = Path.Combine(fixtures, "numeric.xlsx")
        WriteWorkbook(numeric, New List(Of Object()) From {New Object() {123456.0R}})
        Check(BatchImporter.FromFile(numeric, 100).Errors.Any(Function(x) x.Contains("文字格式")), "numeric Excel SN rejected")
        Dim sheets = Path.Combine(fixtures, "sheets.xlsx")
        WriteWorkbook(sheets, New List(Of Object()) From {New Object() {"SN001"}}, True)
        Check(BatchImporter.FromFile(sheets, 100).Errors.Any(Function(x) x.Contains("工作表")), "multiple populated sheets rejected")
        Dim xls = Path.Combine(fixtures, "legacy.xls")
        WriteBiff2(xls, New String() {"SN", "000009", "SN001"})
        Dim legacy = BatchImporter.FromFile(xls, 100)
        Check(legacy.Errors.Count = 0 AndAlso legacy.Serials.SequenceEqual(New String() {"000009", "SN001"}), "real BIFF XLS parsed")
        Dim drop As New DataObject()
        drop.SetData(DataFormats.FileDrop, New String() {xlsx})
        Check(BatchImportForm.IsSupportedDrop(drop), "XLSX drag accepted")
        drop.SetData(DataFormats.FileDrop, New String() {utf8, xlsx})
        Check(Not BatchImportForm.IsSupportedDrop(drop), "multiple-file drop rejected clearly")
        Using dialog As New BatchImportForm(100)
            Prepare(dialog)
            Field(Of TextBox)(dialog, "input").Text = "SN" & vbCrLf & "SN001" & vbCrLf & "SN002"
            Field(Of Button)(dialog, "analyzeButton").PerformClick()
            Check(Field(Of Button)(dialog, "addButton").Enabled, "batch preview enables valid import")
            Check(dialog.ImportResult.Serials.Count = 2, "batch preview contents")
            Screenshot(dialog, "batch.png")
            Field(Of TextBox)(dialog, "input").AppendText(vbCrLf & "BAD" & vbTab & "COL")
            Check(Not Field(Of Button)(dialog, "addButton").Enabled, "edited preview invalidates prior validation")
            Field(Of Button)(dialog, "analyzeButton").PerformClick()
            Check(Not Field(Of Button)(dialog, "addButton").Enabled, "invalid batch cannot be submitted")
        End Using
    End Sub
    Private Sub TestLogin()
        Dim repository As New FakeRepository()
        Using form As New LoginForm(repository, New AppOptions())
            Prepare(form)
            Check(repository.StartupCalls = 1, "startup checked before login")
            Check(Field(Of Label)(form, "statusLabel").Text.Contains("檢查通過"), "startup feedback")
            Screenshot(form, "login.png")
            Click(form, "LoginClicked")
            Check(repository.LoginCalls = 0, "empty employee never queried")
            Field(Of TextBox)(form, "employeeInput").Text = "UNKNOWN"
            Click(form, "LoginClicked")
            Check(form.DialogResult <> DialogResult.OK, "invalid employee cannot log in")
            Check(Field(Of Label)(form, "statusLabel").Text.Contains("停用"), "employee feedback")
            repository.LoginFailure = New ScanFailureException("資料庫無法使用", Nothing, False, True)
            Field(Of TextBox)(form, "employeeInput").Text = "E001"
            Click(form, "LoginClicked")
            Check(form.DialogResult <> DialogResult.OK, "failed connection cannot log in")
            repository.LoginFailure = Nothing
            Field(Of TextBox)(form, "employeeInput").Text = " E001 "
            Click(form, "LoginClicked")
            Check(form.LoginUser.Number = "E001" AndAlso form.LoginUser.Name = "測試員工", "employee number and name returned")
            Check(form.DialogResult = DialogResult.OK, "valid login")
        End Using
        repository = New FakeRepository With {.StartupFailure = New InvalidOperationException("缺少唯一索引")}
        Using form As New LoginForm(repository, New AppOptions())
            Prepare(form)
            Check(Field(Of Button)(form, "loginButton").Text = "重新檢查", "missing schema offers recheck")
            Click(form, "LoginClicked")
            Check(repository.LoginCalls = 0, "schema failure prevents login")
            repository.StartupFailure = Nothing
            Click(form, "LoginClicked")
            Check(Field(Of Button)(form, "loginButton").Text = "登入", "startup recheck recovers")
        End Using
    End Sub
    Private Sub TestQueueAndTotals()
        Dim repository As New FakeRepository()
        repository.Seed("OLD001", "PLFSG")
        Using form As New ScanForm(repository, User(), Clock(), New AppOptions())
            Prepare(form)
            Check(Field(Of Label)(form, "databaseLabel").Text.Contains("1 個 SN"), "database distinct initial count")
            Check(Field(Of Label)(form, "countLabel").Text.Contains("0 筆"), "session starts at zero")
            Submit(form, "")
            Check(repository.ScanCalls = 0, "blank SN never saved")
            Submit(form, "UNKNOWN")
            Check(Rows(form).Count = 0, "unknown SN not a success")
            Check(Field(Of TextBox)(form, "snInput").Text = "UNKNOWN", "failed SN retained")
            Submit(form, " SN001 ")
            Check(Rows(form).Count = 1 AndAlso Rows(form)(0).SerialNumber = "SN001", "single save")
            Check(Rows(form)(0).Station = "PLFSG" AndAlso Rows(form)(0).ActualStation = "PLFS", "raw station preserved and actual station shown")
            Check(Rows(form)(0).EmployeeNumber = "E001", "logged-in employee used")
            Check(Rows(form)(0).RecordIp = "10.20.30.40", "new scan carries recorded client IP")
            PumpUntil(Function() Field(Of Label)(form, "databaseLabel").Text.Contains("2 個 SN"), "distinct total refreshes after successful save")
            repository.Station = "PLFSF"
            Submit(form, "SN001")
            Check(Rows(form).Count = 1, "different status same actual station blocked")
            Check(Field(Of Label)(form, "statusLabel").Text.Contains("已掃描"), "duplicate shown")
            repository.Station = "PLFTG"
            Submit(form, "SN001")
            Check(Rows(form).Count = 2, "different station allowed")
            Check(Field(Of Label)(form, "databaseLabel").Text.Contains("2 個 SN"), "same SN different station does not increase distinct total")
            Check(Field(Of Label)(form, "countLabel").Text.Contains("2 筆"), "session counts inserted rows")
            repository.Pending = New TaskCompletionSource(Of Boolean)()
            Dim pending = repository.Pending
            Submit(form, "SN002")
            Check(Field(Of TextBox)(form, "snInput").Enabled, "scanner remains enabled during save")
            Submit(form, "SN003")
            Check(repository.ScanCalls = 5, "only first queued request in flight")
            Check(Field(Of Label)(form, "queueLabel").Text.Contains("等待：1"), "second scan queued")
            Submit(form, "SN003")
            Check(Field(Of Label)(form, "queueLabel").Text.Contains("等待：1"), "same pending SN not queued twice")
            Check(Not Field(Of Button)(form, "switchButton").Enabled, "switch disabled while pending")
            Click(form, "SwitchClicked")
            Check(Not form.SwitchEmployee, "pending switch ignored")
            form.Close()
            Check(Not form.IsDisposed, "pending close blocked")
            pending.SetResult(True)
            PumpUntil(Function() Rows(form).Count = 4, "queued scans completed")
            Check(repository.Saved.Values.Select(Function(r) r.SerialNumber).Distinct().Count() = 4, "all received SN persisted in simulation")
            Dim before = Field(Of Label)(form, "statusLabel").Text
            repository.SummaryFailure = True
            Dim refresh = DirectCast(Invoke(form, "RefreshSummaryAsync"), Task)
            PumpUntil(Function() refresh.IsCompleted, "summary failure completed")
            Check(Field(Of Label)(form, "databaseLabel").Text.Contains("尚未更新"), "stale database total marked")
            Check(Field(Of Label)(form, "statusLabel").Text = before, "summary failure does not replace save outcome")
            repository.SummaryFailure = False
            Dim validRefresh = DirectCast(Invoke(form, "RefreshSummaryAsync"), Task)
            PumpUntil(Function() validRefresh.IsCompleted, "summary refreshed after recovery")
            Screenshot(form, "scan.png")
            Click(form, "SwitchClicked")
            Check(form.SwitchEmployee, "switch allowed when queue empty")
        End Using
    End Sub
    Private Sub TestRecoveryAndBatchDialog()
        Dim repository As New FakeRepository With {.LoseAcknowledgementOnce = True}
        Using form As New ScanForm(repository, User(), Clock(), New AppOptions())
            Prepare(form)
            Submit(form, "RECOVER1")
            Check(Rows(form).Count = 0, "uncertain save not immediately counted")
            Check(repository.Saved.Count = 1, "simulated commit completed despite lost acknowledgement")
            Check(Field(Of Button)(form, "retryButton").Enabled, "uncertain request can be verified")
            Dim original = repository.Requests(0)
            Click(form, "ClearClicked")
            Check(Field(Of Button)(form, "retryButton").Enabled, "uncertain request cannot be cleared")
            repository.Station = "NEXTG"
            repository.ClientIp = "10.20.30.99"
            Click(form, "RetryClicked")
            Check(Rows(form).Count = 1 AndAlso Rows(form)(0).Recovered, "retry confirms original operation")
            Check(repository.Requests(1).OperationId = original.OperationId, "retry preserves operation ID")
            Check(Rows(form)(0).Station = "PLFSG", "retry does not adopt changed WIP station")
            Check(Rows(form)(0).RecordIp = "10.20.30.40", "retry keeps original recorded IP")
            Check(repository.Saved.Count = 1, "recovery does not reinsert")
            Check(Field(Of Label)(form, "countLabel").Text.Contains("1 筆"), "recovery counted once")
            Dim list = New List(Of String) From {"BATCH001", "BATCH002", "BATCH003"}
            Invoke(form, "EnqueueSerials", list)
            Dim worker = DirectCast(Invoke(form, "ProcessQueueAsync"), Task)
            PumpUntil(Function() worker.IsCompleted, "batch queue completed")
            Check(Rows(form).Count = 4, "batch uses same save path")
            Check(repository.Requests.Select(Function(r) r.EmployeeNumber).All(Function(n) n = "E001"), "batch employee immutable")
            Dim history = repository.GetHistoryAsync("BATCH002").Result
            Check(history.Count = 1, "saved SN history query")
            Using historyForm As New HistoryForm(repository, "BATCH002")
                Prepare(historyForm)
                Dim historyGrid = Field(Of DataGridView)(historyForm, "grid")
                Check(historyGrid.Columns("RecordIpDisplay").HeaderText = "記錄 IP", "history header changed to recorded IP")
                Check(historyGrid.Columns("RecordIpDisplay").DataPropertyName = "RecordIpDisplay", "history uses IP display property")
                Check(DirectCast(historyGrid.DataSource, List(Of ScanRecord))(0).RecordIp = "10.20.30.99", "history reads IP saved for that operation")
                Screenshot(historyForm, "history-ip.png")
            End Using
        End Using
    End Sub
    Private Sub TestCapacityAndRestart()
        Dim repository As New FakeRepository()
        Dim settings As New AppOptions With {.VisibleRecordLimit = 20, .QueueLimit = 30}
        Using form As New ScanForm(repository, User(), Clock(), settings)
            Prepare(form)
            Click(form, "PauseClicked")
            Check(Field(Of Label)(form, "queueLabel").Text.Contains("已暫停"), "manual pause")
            Invoke(form, "EnqueueSerials", Enumerable.Range(1, 25).Select(Function(n) "CAP" & n.ToString()).ToList())
            Check(repository.ScanCalls = 0, "paused queue does not save")
            Try
                Invoke(form, "EnqueueSerials", Enumerable.Range(30, 10).Select(Function(n) "CAP" & n.ToString()).ToList())
                Throw New Exception("Expected capacity rejection")
            Catch ex As TargetInvocationException
                Check(TypeOf ex.InnerException Is InvalidOperationException, "capacity rejection explicit")
            End Try
            Check(Field(Of Label)(form, "queueLabel").Text.Contains("等待：25"), "oversized batch adds nothing")
            Click(form, "PauseClicked")
            PumpUntil(Function() Field(Of Label)(form, "countLabel").Text.Contains("25 筆"), "resume completes queued batch")
            Check(Rows(form).Count = 20, "visible list bounded")
            Check(Field(Of Label)(form, "countLabel").Text.Contains("25 筆"), "count retained after visible row trim")
        End Using
        Using restarted As New ScanForm(repository, User(), Clock(), settings)
            Prepare(restarted)
            Check(Rows(restarted).Count = 0, "restart does not restore session list per scope")
            Check(Field(Of Label)(restarted, "countLabel").Text.Contains("0 筆"), "restart session count zero per scope")
            Check(Field(Of Label)(restarted, "databaseLabel").Text.Contains("25 個 SN"), "restart reads database distinct total")
        End Using
    End Sub
    Private Sub TestSafeLogs()
        AppLog.Write("test-sanitized", New ScanRequest With {.SerialNumber = "LOGSN", .EmployeeNumber = "E001"}, New Exception("Password=DO_NOT_LOG_THIS"))
        Dim text = String.Join("", Directory.GetFiles(AppLog.RootDirectory, "*.log").Select(Function(p) File.ReadAllText(p)))
        Check(Not text.Contains("DO_NOT_LOG_THIS"), "exception text not logged")
        Check(text.Contains("LOGSN") AndAlso text.Contains("TSN:"), "log has SN and operation ID")
        Check(Not LoginForm.SafeMessage(New ArgumentException("Password=DO_NOT_SHOW")).Contains("DO_NOT_SHOW"), "configuration errors sanitized")
        Check(GetType(ScanRepository).Assembly.EntryPoint.DeclaringType.FullName = "TempSNCollector.Program", "executable entry point is Program.Main")
        Check(GetType(ScanRepository).Assembly.EntryPoint.GetCustomAttributes(GetType(STAThreadAttribute), False).Length = 1, "WinForms entry point STA")
    End Sub
    Private Sub TestRecordedIp()
        Dim normalized As String = Nothing
        Check(RecordIpRules.TryNormalize("10.20.30.40", normalized) AndAlso normalized = "10.20.30.40", "IPv4 recorded IP accepted")
        Check(RecordIpRules.TryNormalize(" 192.168.10.21 ", normalized) AndAlso normalized = "192.168.10.21", "IPv4 whitespace normalized")
        Check(RecordIpRules.TryNormalize("2001:0db8:0000:0000:0000:0000:0000:0001", normalized) AndAlso normalized = "2001:db8::1", "IPv6 recorded IP accepted")
        Check(RecordIpRules.TryNormalize("::ffff:192.0.2.1", normalized), "IPv4 mapped IPv6 accepted")
        For Each raw In New String() {Nothing, "", "OLD-PC", "123456", "10.1.1.999", "10.1.1", "0.0.0.0", "::"}
            Check(Not RecordIpRules.TryNormalize(raw, normalized), "invalid or legacy value not treated as recorded IP")
        Next
        Check(New ScanRecord With {.RecordIp = "OLD-PC"}.RecordIpDisplay = "舊資料：OLD-PC", "legacy computer name explicitly labeled")
        Check(New ScanRecord With {.RecordIp = Nothing}.RecordIpDisplay = "—", "missing legacy IP shown as unavailable")
        Check(New ScanRecord With {.RecordIp = "2001:db8::1"}.RecordIpDisplay = "2001:db8::1", "recorded IPv6 display")
    End Sub
    Private Sub TestBatchModalIntegration()
        Dim repository As New FakeRepository()
        Using form As New ScanForm(repository, User(), Clock(), New AppOptions())
            Prepare(form)
            Using timer As New System.Windows.Forms.Timer With {.Interval = 20}
                AddHandler timer.Tick, Sub(sender, e)
                                           Dim dialog = Application.OpenForms.OfType(Of BatchImportForm)().FirstOrDefault()
                                           If dialog Is Nothing Then Return
                                           timer.Stop()
                                           Field(Of TextBox)(dialog, "input").Text = "SN" & vbCrLf & "MODAL001" & vbCrLf & "MODAL002"
                                           Field(Of Button)(dialog, "analyzeButton").PerformClick()
                                           Field(Of Button)(dialog, "addButton").PerformClick()
                                       End Sub
                timer.Start()
                Dim method = form.GetType().GetMethod("OpenBatchAsync", BindingFlags.Instance Or BindingFlags.NonPublic)
                Dim operation = DirectCast(method.Invoke(form, New Object() {Nothing}), Task)
                PumpUntil(Function() operation.IsCompleted, "double-click batch workflow completes")
                operation.GetAwaiter().GetResult()
                Check(Rows(form).Count = 2, "validated modal batch reaches scan queue")
                Check(repository.Saved.Values.All(Function(r) r.SerialNumber.StartsWith("MODAL")), "modal sends correct serials")
            End Using
        End Using
    End Sub
    Private Sub TestScannerFocus()
        Dim repository As New FakeRepository()
        Using form As New ScanForm(repository, User(), Clock(), New AppOptions())
            Prepare(form)
            Field(Of DataGridView)(form, "grid").Focus()
            Dim key As New KeyPressEventArgs("S"c)
            Invoke(form, "OnKeyPress", key)
            Check(key.Handled AndAlso Field(Of TextBox)(form, "snInput").Text = "S", "first scanner character captured after grid focus")
            Field(Of TextBox)(form, "snInput").Text = "KEYBOARD001"
            Dim method = form.GetType().GetMethod("ProcessCmdKey", BindingFlags.Instance Or BindingFlags.NonPublic)
            Dim accepted = CBool(method.Invoke(form, New Object() {New Message(), Keys.Enter}))
            PumpUntil(Function() Rows(form).Count = 1, "Enter submits scanner input")
            Check(accepted AndAlso Rows(form)(0).SerialNumber = "KEYBOARD001", "Enter handled without duplicate submission")
        End Using
    End Sub
    Private Sub TestSourceParameterBinding()
        Dim repository As New ScanRepository("unused")
        Dim columnType = GetType(ScanRepository).GetNestedType("ColumnInfo", BindingFlags.NonPublic)
        Dim values = DirectCast(GetType(ScanRepository).GetField("columns", BindingFlags.NonPublic Or BindingFlags.Instance).GetValue(repository), Collections.IDictionary)
        Dim metadata = Activator.CreateInstance(columnType)
        columnType.GetField("Kind").SetValue(metadata, Data.SqlDbType.VarChar)
        columnType.GetField("Size").SetValue(metadata, 8)
        values.Add("employee.emp_no", metadata)
        Dim method = GetType(ScanRepository).GetMethod("AddSource", BindingFlags.NonPublic Or BindingFlags.Instance)
        Using command As New Data.SqlClient.SqlCommand()
            method.Invoke(repository, New Object() {command, "@employee", "E001", "employee.emp_no"})
            Check(command.Parameters("@employee").SqlDbType = Data.SqlDbType.VarChar, "source parameter uses real varchar type")
            Check(command.Parameters("@employee").Size = 8, "source parameter uses real column length")
        End Using
        Using command As New Data.SqlClient.SqlCommand()
            Try
                method.Invoke(repository, New Object() {command, "@employee", "123456789", "employee.emp_no"})
                Throw New Exception("Expected source length rejection")
            Catch ex As TargetInvocationException
                Check(TypeOf ex.InnerException Is InputValidationException, "source overlength rejected without truncation")
            End Try
        End Using
    End Sub
    Private Sub ReadOnlyStartup(path As String)
        Dim config As New Xml.XmlDocument()
        config.Load(path)
        Dim setting = config.SelectSingleNode("/configuration/connectionStrings/add[@name='MainDb']").Attributes("connectionString").Value
        Dim repository As New ScanRepository(setting, New AppOptions())
        Try
            repository.InitializeAsync().GetAwaiter().GetResult()
            Dim summary = repository.GetSummaryAsync().GetAwaiter().GetResult()
            Console.WriteLine("READ_ONLY_STARTUP_READY; DISTINCT_SN_QUERY_PASS; COUNT=" & summary.DistinctSnCount.ToString())
        Catch ex As InvalidOperationException
            If ex.Message.Contains("003") OrElse ex.Message.Contains("station_key") Then
                Console.WriteLine("READ_ONLY_STARTUP_GUARD_PASS: existing schema requires migration 003; no INSERT attempted.")
            Else
                Throw
            End If
        End Try
    End Sub
    Private Sub WriteWorkbook(path As String, rows As List(Of Object()), Optional secondSheet As Boolean = False)
        Using stream As New FileStream(path, FileMode.Create)
            Using zip As New ZipArchive(stream, ZipArchiveMode.Create)
                Dim sheets = If(secondSheet, 2, 1)
                Put(zip, "[Content_Types].xml", "<Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types""><Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/><Default Extension=""xml"" ContentType=""application/xml""/><Override PartName=""/xl/workbook.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml""/>" & String.Join("", Enumerable.Range(1, sheets).Select(Function(i) "<Override PartName=""/xl/worksheets/sheet" & i.ToString() & ".xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/>")) & "</Types>")
                Put(zip, "_rels/.rels", "<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships""><Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"" Target=""xl/workbook.xml""/></Relationships>")
                Put(zip, "xl/workbook.xml", "<workbook xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"" xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships""><sheets>" & String.Join("", Enumerable.Range(1, sheets).Select(Function(i) "<sheet name=""Sheet" & i.ToString() & """ sheetId=""" & i.ToString() & """ r:id=""rId" & i.ToString() & """/>")) & "</sheets></workbook>")
                Put(zip, "xl/_rels/workbook.xml.rels", "<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">" & String.Join("", Enumerable.Range(1, sheets).Select(Function(i) "<Relationship Id=""rId" & i.ToString() & """ Type=""http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"" Target=""worksheets/sheet" & i.ToString() & ".xml""/>")) & "</Relationships>")
                Dim xml As New StringBuilder("<worksheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main""><sheetData>")
                For row As Integer = 0 To rows.Count - 1
                    xml.Append("<row r=""").Append(row + 1).Append(""">")
                    For column As Integer = 0 To rows(row).Length - 1
                        Dim value = rows(row)(column)
                        If value Is Nothing Then Continue For
                        Dim address = ChrW(AscW("A"c) + column) & (row + 1).ToString()
                        If TypeOf value Is String Then
                            xml.Append("<c r=""").Append(address).Append(""" t=""inlineStr""><is><t>").Append(Security.SecurityElement.Escape(DirectCast(value, String))).Append("</t></is></c>")
                        Else
                            xml.Append("<c r=""").Append(address).Append(""" t=""n""><v>").Append(Convert.ToString(value, Globalization.CultureInfo.InvariantCulture)).Append("</v></c>")
                        End If
                    Next
                    xml.Append("</row>")
                Next
                xml.Append("</sheetData></worksheet>")
                For sheet As Integer = 1 To sheets
                    Put(zip, "xl/worksheets/sheet" & sheet.ToString() & ".xml", xml.ToString())
                Next
            End Using
        End Using
    End Sub
    Private Sub Put(zip As ZipArchive, path As String, text As String)
        Using writer As New StreamWriter(zip.CreateEntry(path).Open(), New UTF8Encoding(False))
            writer.Write(text)
        End Using
    End Sub
    Private Sub WriteBiff2(path As String, values As String())
        Using writer As New BinaryWriter(File.Create(path))
            writer.Write(CUShort(&H9))
            writer.Write(CUShort(4))
            writer.Write(CUShort(2))
            writer.Write(CUShort(&H10))
            For row As Integer = 0 To values.Length - 1
                Dim bytes = Encoding.ASCII.GetBytes(values(row))
                writer.Write(CUShort(&H4))
                writer.Write(CUShort(8 + bytes.Length))
                writer.Write(CUShort(row))
                writer.Write(CUShort(0))
                writer.Write(New Byte() {0, 0, 0})
                writer.Write(CByte(bytes.Length))
                writer.Write(bytes)
            Next
            writer.Write(CUShort(&HA))
            writer.Write(CUShort(0))
        End Using
    End Sub
End Module

Friend Class FakeRepository
    Implements IScanRepository
    Public StartupCalls As Integer
    Public LoginCalls As Integer
    Public ScanCalls As Integer
    Public StartupFailure As Exception
    Public LoginFailure As Exception
    Public SummaryFailure As Boolean
    Public Station As String = "PLFSG"
    Public ClientIp As String = "10.20.30.40"
    Public Pending As TaskCompletionSource(Of Boolean)
    Public LoseAcknowledgementOnce As Boolean
    Public ReadOnly Saved As New Dictionary(Of String, ScanRecord)()
    Public ReadOnly Requests As New List(Of ScanRequest)()
    Public Sub Seed(sn As String, stationValue As String)
        Dim record As New ScanRecord With {.SerialNumber = sn, .Station = stationValue, .Model = "範例機種", .WorkOrder = "B123456", .EmployeeNumber = "E001", .RecordIp = "10.20.30.40", .ScanTime = New DateTime(2026, 11, 1, 15, 0, 0), .OperationId = "TSN:" & Guid.NewGuid().ToString("N")}
        Saved.Add(record.OperationId, record)
    End Sub
    Public Function InitializeAsync() As Task(Of StartupInfo) Implements IScanRepository.InitializeAsync
        StartupCalls += 1
        If StartupFailure IsNot Nothing Then Return Task.FromException(Of StartupInfo)(StartupFailure)
        Return Task.FromResult(New StartupInfo With {.ServerTime = New DateTime(2026, 11, 1, 15, 0, 0)})
    End Function
    Public Function GetEmployeeAsync(employee As String) As Task(Of EmployeeInfo) Implements IScanRepository.GetEmployeeAsync
        LoginCalls += 1
        If LoginFailure IsNot Nothing Then Return Task.FromException(Of EmployeeInfo)(LoginFailure)
        Return Task.FromResult(If(employee = "E001", New EmployeeInfo With {.Number = "E001", .Name = "測試員工"}, Nothing))
    End Function
    Public Async Function SaveScanAsync(request As ScanRequest) As Task(Of ScanRecord) Implements IScanRepository.SaveScanAsync
        ScanCalls += 1
        Requests.Add(request)
        If Saved.ContainsKey(request.OperationId) Then
            Saved(request.OperationId).Recovered = True
            Return Saved(request.OperationId)
        End If
        If request.SerialNumber = "UNKNOWN" Then Throw New InvalidOperationException("WIP 中查無此 SN，未儲存。")
        If request.Snapshot Is Nothing Then request.Snapshot = New ScanRecord With {.SerialNumber = request.SerialNumber, .Station = Station, .Model = "範例機種", .WorkOrder = "B123456", .ScanTime = request.ScanTime, .EmployeeNumber = request.EmployeeNumber, .RecordIp = ClientIp, .OperationId = request.OperationId}
        If Pending IsNot Nothing Then
            Dim wait = Pending
            Pending = Nothing
            Await wait.Task
        End If
        If Saved.Values.Any(Function(r) r.SerialNumber = request.SerialNumber AndAlso r.ActualStation = request.Snapshot.ActualStation) Then Throw New InvalidOperationException("此 SN 在目前實際站位已掃描，未新增重複記錄。")
        Saved.Add(request.OperationId, request.Snapshot)
        If LoseAcknowledgementOnce Then
            LoseAcknowledgementOnce = False
            Throw New ScanFailureException("保存結果未確認，請核對本筆。", Nothing, True, True)
        End If
        Return request.Snapshot
    End Function
    Public Function FindRequestAsync(request As ScanRequest) As Task(Of ScanRecord) Implements IScanRepository.FindRequestAsync
        Return Task.FromResult(If(Saved.ContainsKey(request.OperationId), Saved(request.OperationId), Nothing))
    End Function
    Public Function GetSummaryAsync() As Task(Of DatabaseSummary) Implements IScanRepository.GetSummaryAsync
        If SummaryFailure Then Return Task.FromException(Of DatabaseSummary)(New InvalidOperationException("讀取數量失敗"))
        Return Task.FromResult(New DatabaseSummary With {.DistinctSnCount = Saved.Values.Select(Function(r) r.SerialNumber).Distinct().LongCount(), .ServerTime = New DateTime(2026, 11, 1, 15, 0, 0)})
    End Function
    Public Function GetHistoryAsync(serialNumber As String) As Task(Of List(Of ScanRecord)) Implements IScanRepository.GetHistoryAsync
        Return Task.FromResult(Saved.Values.Where(Function(r) r.SerialNumber = serialNumber).OrderByDescending(Function(r) r.ScanTime).Take(100).ToList())
    End Function
End Class
