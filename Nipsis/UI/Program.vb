Imports System.Linq
Imports System.Threading
Imports System.Windows.Forms

Public Module Program

    <STAThread>
    Public Sub Main(args As String())
        ' hidden test modes used by .github/workflows/update-test.yml (no window)
        Dim tIdx As Integer = Array.IndexOf(args, "--update-test")
        If tIdx >= 0 AndAlso tIdx + 1 < args.Length Then
            Updater.SecureFolder = AddressOf AdminFolder.Ensure
            UpdateSelfTest(args(tIdx + 1))
            Return
        End If
        Dim sIdx As Integer = Array.IndexOf(args, "--similar-test")
        If sIdx >= 0 AndAlso sIdx + 2 < args.Length Then
            SimilarSelfTest(args(sIdx + 1), args(sIdx + 2))
            Return
        End If
        Dim vIdx As Integer = Array.IndexOf(args, "--version-to")
        If vIdx >= 0 AndAlso vIdx + 1 < args.Length Then
            IO.File.WriteAllText(args(vIdx + 1), Updater.CurrentVersion().ToString(3))
            Return
        End If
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

    ''' <summary>Groups the pictures of a folder exactly like the Similar pictures search (level "close") and writes the groups.</summary>
    Private Sub SimilarSelfTest(folder As String, resultFile As String)
        Dim lines As New List(Of String)
        Try
            Dim items As New List(Of (File As FileEntry, Print As PicturePrint))
            For Each f In IO.Directory.GetFiles(folder)
                Dim fi As New IO.FileInfo(f)
                Dim p = PicturePrints.Make(f)
                If p Is Nothing Then
                    lines.Add("unreadable" & vbTab & fi.Name)
                    Continue For
                End If
                items.Add((New FileEntry With {.FullPath = f, .Size = fi.Length, .Modified = fi.LastWriteTime}, p))
            Next
            For level As Integer = 0 To 2
                For Each g In SimilarPictures.Group(items, level)
                    lines.Add("group" & level & vbTab & String.Join(vbTab, g.Files.Select(Function(x) IO.Path.GetFileName(x.FullPath))))
                Next
            Next
        Catch ex As Exception
            lines.Add("failed" & vbTab & ex.ToString())
        End Try
        IO.File.WriteAllLines(resultFile, lines)
    End Sub

    ''' <summary>Checks for the newest release, downloads it and replaces this exe exactly like the update window does; writes the result.</summary>
    Private Sub UpdateSelfTest(resultFile As String)
        Try
            Dim info = Updater.GetLatestAsync().GetAwaiter().GetResult()
            If info Is Nothing Then Throw New InvalidOperationException("no release found")
            If info.Version <= Updater.CurrentVersion() Then Throw New InvalidOperationException("this copy (" & Updater.CurrentVersion().ToString(3) & ") is not older than " & info.Version.ToString(3))
            Dim prepared = Updater.PrepareAsync(info, Nothing).GetAwaiter().GetResult()
            If Not prepared.Verified Then Throw New InvalidOperationException("the download could not be verified")
            Updater.ReplaceRunningExe(prepared)
            IO.File.WriteAllText(resultFile, "ok " & info.Version.ToString(3) & vbLf & "written " & ProcessIo.BytesWritten())
        Catch ex As Exception
            IO.File.WriteAllText(resultFile, "failed " & ex.ToString())
        End Try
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
