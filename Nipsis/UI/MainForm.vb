Imports System.Collections.Generic
Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>The main window: the tools on the left, the open tool on the right.</summary>
Public Class MainForm
    Inherits Form

    Private ReadOnly _sidebar As New Panel With {.Dock = DockStyle.Left, .Width = 240}
    Private ReadOnly _content As New Panel With {.Dock = DockStyle.Fill}
    Private ReadOnly _nav As New List(Of NavButton)
    Private ReadOnly _pages As New Dictionary(Of NavButton, Func(Of ToolPage))
    Private ReadOnly _made As New Dictionary(Of NavButton, ToolPage)
    Private ReadOnly _updateBanner As FlatButton
    Private _settings As SettingsPage
    Private _latest As UpdateInfo

    Public Sub New()
        Text = "Nipsis"
        Icon = UiTheme.AppIcon(32)
        Font = UiTheme.BodyFont
        StartPosition = FormStartPosition.CenterScreen
        MinimumSize = New Size(980, 620)
        Size = New Size(1240, 780)
        BackColor = UiTheme.Back
        AutoScaleMode = AutoScaleMode.Dpi
        _sidebar.BackColor = UiTheme.Sidebar
        _content.BackColor = UiTheme.Back

        ' logo
        Dim logo As New Panel With {.Dock = DockStyle.Top, .Height = 76, .BackColor = UiTheme.Sidebar}
        Dim pic As New PictureBox With {.Image = UiTheme.AppIcon(48).ToBitmap(), .SizeMode = PictureBoxSizeMode.Zoom,
                                        .Size = New Size(36, 36), .Location = New Point(20, 20), .BackColor = Color.Transparent}
        Dim name = UiTheme.MakeLabel("Nipsis", False, New Font("Segoe UI Semibold", 15.0F))
        name.Location = New Point(62, 19)
        Dim tagline = UiTheme.MakeLabel(Lang.Tr("PC cleaning and care"), True)
        tagline.Location = New Point(64, 46)
        logo.Controls.Add(pic)
        logo.Controls.Add(name)
        logo.Controls.Add(tagline)

        Dim list As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False,
                                              .AutoScroll = True, .BackColor = UiTheme.Sidebar, .Padding = New Padding(0, 6, 0, 0)}
        AddSection(list, Lang.Tr("Clean up"))
        AddNav(list, Lang.Tr("Disk Cleaner"), ChrW(&HE74D), Function() New CleanerPage())
        AddNav(list, Lang.Tr("Shortcuts Fixer"), ChrW(&HE71B), Function() New ShortcutsPage())
        AddNav(list, Lang.Tr("Uninstall Manager"), ChrW(&HE7B8), Function() New UninstallPage())
        AddSection(list, Lang.Tr("Speed up"))
        AddNav(list, Lang.Tr("Startup Manager"), ChrW(&HE7E8), Function() New StartupPage())
        AddNav(list, Lang.Tr("Context Menu"), ChrW(&HE8FD), Function() New ContextMenuPage())
        AddNav(list, Lang.Tr("Software Update"), ChrW(&HE895), Function() New UpdatesPage())
        AddSection(list, Lang.Tr("Health and repair"))
        AddNav(list, Lang.Tr("Windows Repair"), ChrW(&HE90F), Function() New RepairPage())
        AddNav(list, Lang.Tr("Drive Health"), ChrW(&HE9D9), Function() New DriveHealthPage())
        AddSection(list, Lang.Tr("Files"))
        AddNav(list, Lang.Tr("Disk Space"), ChrW(&HEDA2), Function() New DiskSpacePage())
        AddNav(list, Lang.Tr("Duplicate Files"), ChrW(&HE8C8), Function() New DuplicatesPage())

        Dim bottom As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .FlowDirection = FlowDirection.TopDown, .WrapContents = False,
                                                .AutoSize = True, .BackColor = UiTheme.Sidebar, .Padding = New Padding(0, 0, 0, 12)}
        _updateBanner = New FlatButton("", ButtonKind.Primary, ChrW(&HE896)) With {.Visible = False, .Width = 208, .Margin = New Padding(16, 0, 0, 8)}
        AddHandler _updateBanner.Click, Sub() ShowUpdateDialog()
        bottom.Controls.Add(_updateBanner)
        AddNav(bottom, Lang.Tr("Settings"), ChrW(&HE713), Function()
                                                               _settings = New SettingsPage()
                                                               AddHandler _settings.CheckForUpdateRequested, Sub() CheckForUpdates(False)
                                                               Return _settings
                                                           End Function)

        _sidebar.Controls.Add(list)
        _sidebar.Controls.Add(bottom)
        _sidebar.Controls.Add(logo)
        Dim line As New Panel With {.Dock = DockStyle.Left, .Width = 1, .BackColor = UiTheme.Border}
        Controls.Add(_content)
        Controls.Add(line)
        Controls.Add(_sidebar)
        Open(_nav(0))
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UiTheme.ApplyTitleBar(Me)
    End Sub

    Private ReadOnly _started As DateTime = DateTime.Now

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        Log.Write("Closed after " & CInt((DateTime.Now - _started).TotalMinutes) & " min; this run wrote " & Fmt.Bytes(ProcessIo.BytesWritten()) &
                  " and read " & Fmt.Bytes(ProcessIo.BytesRead()))
        MyBase.OnFormClosed(e)
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Log.Write("Started Nipsis " & Updater.CurrentVersion().ToString(3) & " (written while starting: " & Fmt.Bytes(ProcessIo.BytesWritten()) & ")")
        ' after an update: remove the previous exe and show the new version in Windows' installed apps
        Updater.CleanupOldExe()
        Updater.SyncInstalledVersion()
        If Updater.TakeUpdateFailure() Then
            MessageBox.Show(Me, Lang.Tr("The last update could not replace Nipsis.exe (the file was in use). Nipsis is still on the previous version; try the update again."),
                            "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
        If Updater.IsDevBuild() Then
            Log.Write("Update check at start skipped: development build")
        ElseIf Not AppSettings.Current.CheckForUpdates Then
            Log.Write("Update check at start is turned off in Settings")
        Else
            Await Task.Delay(3000)
            CheckForUpdates(True)
        End If
    End Sub

    Private Sub AddSection(host As Control, text As String)
        Dim l = UiTheme.MakeLabel(Capitals(text), True, New Font("Segoe UI Semibold", 8.0F))
        l.Margin = New Padding(24, 14, 0, 4)
        host.Controls.Add(l)
    End Sub

    ''' <summary>"Καθαρισμός" -> "ΚΑΘΑΡΙΣΜΟΣ" (Greek capitals are written without accents).</summary>
    Private Shared Function Capitals(value As String) As String
        Dim d As String = value.Normalize(System.Text.NormalizationForm.FormD)
        Dim sb As New System.Text.StringBuilder()
        For Each c In d
            If System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) <> System.Globalization.UnicodeCategory.NonSpacingMark Then sb.Append(c)
        Next
        Return sb.ToString().Normalize(System.Text.NormalizationForm.FormC).ToUpper(System.Globalization.CultureInfo.CurrentCulture)
    End Function

    Private Sub AddNav(host As Control, text As String, glyph As String, make As Func(Of ToolPage))
        Dim b As New NavButton(text, glyph) With {.Width = 232, .Margin = New Padding(4, 0, 0, 0)}
        AddHandler b.Click, Sub() Open(b)
        host.Controls.Add(b)
        _nav.Add(b)
        _pages(b) = make
    End Sub

    Private Sub Open(b As NavButton)
        For Each n In _nav
            n.Selected = n Is b
        Next
        Dim page As ToolPage = Nothing
        If Not _made.TryGetValue(b, page) Then
            page = _pages(b)()
            UiTheme.Apply(page)
            _made(b) = page
        End If
        _content.SuspendLayout()
        For Each c As Control In _content.Controls
            c.Visible = False
        Next
        If Not _content.Controls.Contains(page) Then _content.Controls.Add(page)
        page.Visible = True
        _content.ResumeLayout()
        page.OnShown()
    End Sub

    ' ---------- updates of Nipsis itself ----------

    Private _askedThisRun As Boolean

    Private Async Sub CheckForUpdates(silent As Boolean)
        Try
            _settings?.SetUpdateText(Lang.Tr("Checking..."), UiTheme.SubText)
            Dim info = Await Updater.GetLatestAsync()
            Log.Write("Update check: this is " & Updater.CurrentVersion().ToString(3) & ", newest release " & If(info Is Nothing, "none found", info.Version.ToString(3)))
            If info IsNot Nothing AndAlso info.Version > Updater.CurrentVersion() Then
                _latest = info
                _updateBanner.Text = Lang.Tr("Update to {0}", info.Version.ToString(3))
                _updateBanner.Visible = True
                _settings?.SetUpdateText(Lang.Tr("Version {0} is available.", info.Version.ToString(3)), UiTheme.Accent)
                ' the check at start also asks right away (once per run), not only with the button in the sidebar
                If Not silent OrElse Not _askedThisRun Then
                    _askedThisRun = True
                    ShowUpdateDialog()
                End If
            Else
                _settings?.SetUpdateText(Lang.Tr("You have the newest version ({0}).", Updater.CurrentVersion().ToString(3)), UiTheme.Good)
            End If
        Catch ex As Exception
            Log.Write("Update check failed", ex)
            _settings?.SetUpdateText(Lang.Tr("Could not check for updates: {0}", ex.Message), UiTheme.Danger)
        End Try
    End Sub

    Private Sub ShowUpdateDialog()
        If _latest Is Nothing Then Return
        Using d As New UpdateDialog(_latest)
            d.ShowDialog(Me)
        End Using
    End Sub
End Class
