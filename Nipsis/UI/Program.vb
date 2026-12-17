Imports System.Linq
Imports System.Threading
Imports System.Windows.Forms

Public Module Program

    <STAThread>
    Public Sub Main(args As String())
        ' one copy at a time (the installer also uses this name to ask you to close Nipsis first)
        ' started by Restart(): wait until the old copy has closed
        Dim afterIdx As Integer = Array.IndexOf(args, "--after")
        If afterIdx >= 0 AndAlso afterIdx + 1 < args.Length Then
            Dim pid As Integer
            If Integer.TryParse(args(afterIdx + 1), pid) Then
                Try
                    Diagnostics.Process.GetProcessById(pid).WaitForExit(15000)
                Catch
                End Try
            End If
        End If
        Dim created As Boolean
        Using m As New Mutex(True, "Nipsis_SingleInstance", created)
            If Not created Then
                ShowRunningCopy()
                Return
            End If
            AddHandler Application.ThreadException, Sub(s, e) Fatal(e.Exception)
            AddHandler AppDomain.CurrentDomain.UnhandledException, Sub(s, e) Fatal(TryCast(e.ExceptionObject, Exception))
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)

            Dim settings = AppSettings.Current
            Lang.Init(settings.Language)
            UiTheme.Init(settings.Theme)
            Updater.SecureFolder = AddressOf AdminFolder.Ensure

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)
            Application.EnableVisualStyles()
            Application.SetCompatibleTextRenderingDefault(False)
            Dim form As New MainForm()
            UiTheme.Apply(form)
            Application.Run(form)
        End Using
    End Sub

    ''' <summary>Closes Nipsis and opens it again (after a settings import).</summary>
    Public Sub Restart()
        Try
            Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo(Environment.ProcessPath, "--after " & Environment.ProcessId) With {.UseShellExecute = False})
        Catch ex As Exception
            Log.Write("Could not start Nipsis again", ex)
        End Try
        Application.Exit()
    End Sub

    <Runtime.InteropServices.DllImport("user32.dll")>
    Private Function ShowWindow(hWnd As IntPtr, nCmdShow As Integer) As Boolean
    End Function
    <Runtime.InteropServices.DllImport("user32.dll")>
    Private Function SetForegroundWindow(hWnd As IntPtr) As Boolean
    End Function

    ''' <summary>Nipsis is already open: bring its window to the front instead of doing nothing.</summary>
    Private Sub ShowRunningCopy()
        Try
            Dim me_ = Diagnostics.Process.GetCurrentProcess()
            For Each p In Diagnostics.Process.GetProcessesByName(me_.ProcessName)
                If p.Id <> me_.Id AndAlso p.MainWindowHandle <> IntPtr.Zero Then
                    ShowWindow(p.MainWindowHandle, 9)        ' SW_RESTORE
                    SetForegroundWindow(p.MainWindowHandle)
                    Exit For
                End If
            Next
        Catch
        End Try
    End Sub

    Private _showingError As Boolean
    Private _lastError As String = ""
    Private _lastErrorTime As DateTime

    ''' <summary>
    ''' Logs an unexpected error and tells the user, but never piles up message boxes: while one is open, or when the
    ''' same error repeats within 30 seconds, it is only logged.
    ''' </summary>
    Private Sub Fatal(ex As Exception)
        Log.Write("Unexpected error", ex, True)
        Dim key As String = If(ex?.GetType().FullName, "") & "|" & If(ex?.Message, "") & "|" & If(ex?.StackTrace, "")
        If _showingError OrElse (key = _lastError AndAlso (DateTime.UtcNow - _lastErrorTime).TotalSeconds < 30) Then Return
        _lastError = key
        _lastErrorTime = DateTime.UtcNow
        _showingError = True
        Try
            Dim where As String = ""
            If ex IsNot Nothing AndAlso ex.StackTrace IsNot Nothing Then
                where = ex.StackTrace.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
            End If
            Dim text As String = Lang.Tr("Something went wrong: {0}", If(ex?.Message, "?"))
            If Not String.IsNullOrWhiteSpace(where) Then text &= Environment.NewLine & Environment.NewLine & where.Trim()
            text &= Environment.NewLine & Environment.NewLine & Lang.Tr("Details were saved in {0}", IO.Path.Combine(AppSettings.DataFolder(), "app.log"))
            MessageBox.Show(text, "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Catch
        Finally
            _showingError = False
        End Try
    End Sub
End Module
