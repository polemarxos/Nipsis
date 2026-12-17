Imports System.Linq
Imports System.Threading
Imports System.Windows.Forms

Public Module Program

    <STAThread>
    Public Sub Main(args As String())
        ' one copy at a time (the installer also uses this name to ask you to close Nipsis first)
        Dim created As Boolean
        Using m As New Mutex(True, "Nipsis_SingleInstance", created)
            If Not created Then Return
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

    Private Sub Fatal(ex As Exception)
        Log.Write("Unexpected error", ex, True)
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
        End Try
    End Sub
End Module
