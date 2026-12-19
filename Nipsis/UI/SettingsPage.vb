Imports System.Diagnostics
Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Settings and About: language, theme, updates of Nipsis itself.</summary>
Public Class SettingsPage
    Inherits ToolPage

    Private ReadOnly _lang As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 220}
    Private ReadOnly _theme As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 220}
    Private ReadOnly _auto As New CheckBox With {.AutoSize = True}
    Private ReadOnly _note As Label
    Public Event CheckForUpdateRequested()

    Public Sub New()
        MyBase.New(Lang.Tr("Settings"), Lang.Tr("Language, appearance and updates of Nipsis."), ChrW(&HE713))
        Dim grid As New TableLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 2, .BackColor = Color.Transparent}
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 170))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        _lang.Items.AddRange({Lang.Tr("Same as Windows"), "English", "Ελληνικά"})
        Dim s = AppSettings.Current
        _lang.SelectedIndex = If(s.Language = "en", 1, If(s.Language = "el", 2, 0))
        _theme.Items.AddRange({Lang.Tr("Same as Windows"), Lang.Tr("Light"), Lang.Tr("Dark")})
        _theme.SelectedIndex = s.Theme
        _auto.Text = Lang.Tr("Check for new versions of Nipsis when it starts")
        _auto.Checked = s.CheckForUpdates
        _note = UiTheme.MakeLabel("", True)

        AddRow(grid, Lang.Tr("Language"), _lang)
        AddRow(grid, Lang.Tr("Theme"), _theme)
        AddRow(grid, "", _auto)
        AddRow(grid, "", _note)

        Dim checkBtn As New FlatButton(Lang.Tr("Check for updates now"), ButtonKind.Neutral, ChrW(&HE895)) With {.Margin = New Padding(0, 10, 8, 0)}
        AddHandler checkBtn.Click, Sub() RaiseEvent CheckForUpdateRequested()
        AddRow(grid, "", checkBtn)

        Dim backup As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent, .Margin = New Padding(0, 6, 0, 0)}
        Dim exportBtn As New FlatButton(Lang.Tr("Export settings..."), ButtonKind.Neutral, ChrW(&HEDE1)) With {.Margin = New Padding(0, 4, 8, 0)}
        Dim importBtn As New FlatButton(Lang.Tr("Import settings..."), ButtonKind.Neutral, ChrW(&HE8B5)) With {.Margin = New Padding(0, 4, 8, 0)}
        AddHandler exportBtn.Click, Sub() ExportSettings()
        AddHandler importBtn.Click, Sub() ImportSettings()
        backup.Controls.Add(exportBtn)
        backup.Controls.Add(importBtn)
        AddRow(grid, Lang.Tr("Backup"), backup)
        Dim debugRow As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = False, .BackColor = Color.Transparent, .Margin = New Padding(0, 6, 0, 0)}
        Dim copyLog As New FlatButton(Lang.Tr("Copy debug log"), ButtonKind.Neutral, ChrW(&HE8C8)) With {.Margin = New Padding(0, 4, 8, 0)}
        Dim openLog As New FlatButton(Lang.Tr("Open log folder"), ButtonKind.Neutral, ChrW(&HE838)) With {.Margin = New Padding(0, 4, 8, 0)}
        AddHandler copyLog.Click, Sub()
                                      Try
                                          Clipboard.SetText(Log.ForReport())
                                          SetUpdateText(Lang.Tr("The debug log was copied. Paste it where you need it (Ctrl+V)."), UiTheme.Good)
                                      Catch ex As Exception
                                          SetUpdateText(Lang.Tr("Could not copy the log: {0}", ex.Message), UiTheme.Danger)
                                      End Try
                                  End Sub
        AddHandler openLog.Click, Sub()
                                      Try
                                          Dim f As String = Log.FilePath()
                                          Dim explorer As String = IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")
                                          Dim arg As String = If(IO.File.Exists(f), "/select,""" & f & """", """" & IO.Path.GetDirectoryName(f) & """")
                                          Diagnostics.Process.Start(New Diagnostics.ProcessStartInfo(explorer, arg) With {.UseShellExecute = False})
                                      Catch ex As Exception
                                          SetUpdateText(ex.Message, UiTheme.Danger)
                                      End Try
                                  End Sub
        debugRow.Controls.Add(copyLog)
        debugRow.Controls.Add(openLog)
        AddRow(grid, Lang.Tr("Problems"), debugRow)
        Dim backupNote = UiTheme.MakeLabel(Lang.Tr("Everything you set in Nipsis: language, theme, ticks, your own cleaner items, duplicate finder folders and options, ignored updates, hidden entries and the start types of services you turned off."), True)
        backupNote.MaximumSize = New Size(620, 0)
        AddRow(grid, "", backupNote)

        Dim about = UiTheme.MakeLabel(Lang.Tr("Nipsis {0}  -  free and open source (MIT license)", Updater.CurrentVersion().ToString(3)), True)
        about.Margin = New Padding(0, 28, 0, 0)
        AddRow(grid, "", about)
        Dim link As New LinkLabel With {.Text = "github.com/" & Updater.Repo, .AutoSize = True, .Font = UiTheme.BodyFont, .Margin = New Padding(0, 4, 0, 0)}
        AddHandler link.LinkClicked, Sub() Process.Start(New ProcessStartInfo("https://github.com/" & Updater.Repo) With {.UseShellExecute = True})
        AddRow(grid, "", link)
        Dim folder As New LinkLabel With {.Text = Lang.Tr("Open the tools folder"), .AutoSize = True, .Font = UiTheme.BodyFont, .Margin = New Padding(0, 4, 0, 0)}
        AddHandler folder.LinkClicked, Sub() OpenInExplorer(AppTools.EnsureToolsFolder())
        AddRow(grid, "", folder)

        AddHandler _lang.SelectedIndexChanged, Sub()
                                                   s.Language = If(_lang.SelectedIndex = 1, "en", If(_lang.SelectedIndex = 2, "el", ""))
                                                   s.Save()
                                                   _note.Text = Lang.Tr("The language changes the next time Nipsis starts.")
                                               End Sub
        AddHandler _theme.SelectedIndexChanged, Sub()
                                                    s.Theme = _theme.SelectedIndex
                                                    s.Save()
                                                    _note.Text = Lang.Tr("The theme changes the next time Nipsis starts.")
                                                End Sub
        AddHandler _auto.CheckedChanged, Sub()
                                             s.CheckForUpdates = _auto.Checked
                                             s.Save()
                                         End Sub
        Body.AutoScroll = True                                  ' small windows: the settings scroll instead of being cut
        Body.Controls.Add(grid)
    End Sub

    Private Sub ExportSettings()
        Using d As New SaveFileDialog With {.Title = Lang.Tr("Export settings"), .Filter = Lang.Tr("Nipsis settings") & " (*.json)|*.json",
                                            .FileName = "Nipsis-settings-" & DateTime.Now.ToString("yyyy-MM-dd") & ".json",
                                            .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)}
            If d.ShowDialog(FindForm()) <> DialogResult.OK Then Return
            Try
                AppSettings.Current.ExportTo(d.FileName)
                SetUpdateText(Lang.Tr("Settings saved to {0}", d.FileName), UiTheme.Good)
            Catch ex As Exception
                Log.Write("Settings export failed", ex)
                MessageBox.Show(FindForm(), Lang.Tr("Could not save the settings: {0}", ex.Message), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub

    Private Sub ImportSettings()
        Using d As New OpenFileDialog With {.Title = Lang.Tr("Import settings"), .Filter = Lang.Tr("Nipsis settings") & " (*.json)|*.json"}
            If d.ShowDialog(FindForm()) <> DialogResult.OK Then Return
            Dim imported As AppSettings
            Try
                imported = AppSettings.ImportFrom(d.FileName)
            Catch ex As Exception
                Log.Write("Settings import failed", ex)
                MessageBox.Show(FindForm(), Lang.Tr("This file is not a Nipsis settings backup."), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End Try
            If MessageBox.Show(FindForm(), Lang.Tr("Replace all current settings with the ones in this file? Nipsis will restart to use them."), "Nipsis",
                               MessageBoxButtons.OKCancel, MessageBoxIcon.Question) <> DialogResult.OK Then Return
            AppSettings.ReplaceCurrent(imported)
            Log.Write("Settings imported from " & d.FileName)
            Program.Restart()
        End Using
    End Sub

    Private Shared Sub AddRow(grid As TableLayoutPanel, label As String, c As Control)
        Dim l = UiTheme.MakeLabel(label)
        l.Margin = New Padding(0, 10, 8, 0)
        If c.Margin = New Padding(3) Then c.Margin = New Padding(0, 6, 0, 0)
        grid.RowCount += 1
        grid.Controls.Add(l, 0, grid.RowCount - 1)
        grid.Controls.Add(c, 1, grid.RowCount - 1)
    End Sub

    ''' <summary>Shown under the update button.</summary>
    Public Sub SetUpdateText(text As String, color As Color)
        _note.Text = text
        _note.ForeColor = color
    End Sub
End Class
