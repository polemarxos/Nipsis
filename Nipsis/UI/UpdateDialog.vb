Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Shows what is new in a release and installs it (checksums checked before anything runs).</summary>
Public Class UpdateDialog
    Inherits Form

    Private ReadOnly _info As UpdateInfo
    Private ReadOnly _progress As New ProgressBar With {.Dock = DockStyle.Bottom, .Height = 6, .Visible = False}
    Private ReadOnly _status As Label
    Private ReadOnly _install As FlatButton
    Private ReadOnly _later As FlatButton

    Public Sub New(info As UpdateInfo)
        _info = info
        Text = Lang.Tr("Nipsis update")
        Icon = UiTheme.AppIcon(32)
        Font = UiTheme.BodyFont
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(520, 380)
        BackColor = UiTheme.Back
        Padding = New Padding(20)

        Dim title = UiTheme.MakeLabel(Lang.Tr("Version {0} is available", info.Version.ToString(3)), False, UiTheme.SectionFont)
        title.Dock = DockStyle.Top
        Dim cur = UiTheme.MakeLabel(Lang.Tr("You have version {0}. What's new:", Updater.CurrentVersion().ToString(3)), True)
        cur.Dock = DockStyle.Top
        cur.Padding = New Padding(0, 4, 0, 8)
        Dim notes As New TextBox With {.Multiline = True, .ReadOnly = True, .Dock = DockStyle.Fill, .ScrollBars = ScrollBars.Vertical,
                                       .Text = Updater.SimpleNotes(info.Notes, 30)}
        If notes.Text = "" Then notes.Text = Lang.Tr("Bug fixes and improvements.")
        _status = UiTheme.MakeLabel("", True)
        _status.Dock = DockStyle.Bottom
        _status.Padding = New Padding(0, 8, 0, 4)
        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .FlowDirection = FlowDirection.RightToLeft, .AutoSize = True,
                                                 .Padding = New Padding(0, 10, 0, 0), .BackColor = Color.Transparent}
        _install = New FlatButton(Lang.Tr("Install now"), ButtonKind.Primary, ChrW(&HE896))
        _later = New FlatButton(Lang.Tr("Later"), ButtonKind.Neutral) With {.Margin = New Padding(0, 0, 8, 0)}
        AddHandler _install.Click, Sub() Install()
        AddHandler _later.Click, Sub() Close()
        buttons.Controls.Add(_install)
        buttons.Controls.Add(_later)

        Controls.Add(notes)
        Controls.Add(cur)
        Controls.Add(title)
        Controls.Add(_progress)
        Controls.Add(_status)
        Controls.Add(buttons)
        UiTheme.Apply(Me)
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UiTheme.ApplyTitleBar(Me)
    End Sub

    Private Async Sub Install()
        _install.Enabled = False
        _later.Enabled = False
        _progress.Visible = True
        _status.Text = Lang.Tr("Downloading...")
        Try
            Dim prepared = Await Updater.PrepareAsync(_info, Sub(p) BeginInvoke(Sub() _progress.Value = Math.Clamp(p, 0, 100)))
            If Not prepared.Verified AndAlso
               MessageBox.Show(Me, Lang.Tr("This release has no checksum to verify the download against. Install it anyway?"), "Nipsis",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
                Close()
                Return
            End If
            Updater.Recheck(prepared)
            Log.Write("Installing update " & _info.Version.ToString(3))
            If prepared.UseInstaller Then
                Updater.LaunchInstaller(prepared.FilePath)
            Else
                Updater.LaunchPortableSwap(prepared.FilePath)
            End If
            Application.Exit()
        Catch ex As Exception
            Log.Write("Update failed", ex)
            _status.Text = ex.Message
            _status.ForeColor = UiTheme.Danger
            _progress.Visible = False
            _install.Enabled = True
            _later.Enabled = True
        End Try
    End Sub
    Protected Overrides Sub OnLoad(e As EventArgs)
        DialogLayout.ScaleForDpi(Me)
        MyBase.OnLoad(e)
    End Sub
End Class
