Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>
''' Adds or edits one of the user's own Disk Cleaner items: a folder (with which files to delete in it) or a single file.
''' </summary>
Public Class CustomCleanDialog
    Inherits Form

    ''' <summary>Names of CustomCleanEntry.Scope values (shown through Tr).</summary>
    Public Shared ReadOnly ScopeNames As String() = {"this folder and its subfolders", "only this folder", "only the subfolders"}

    Private ReadOnly _name As New TextBox With {.Width = 420}
    Private ReadOnly _isFolder As New RadioButton With {.AutoSize = True, .Checked = True}
    Private ReadOnly _isFile As New RadioButton With {.AutoSize = True}
    Private ReadOnly _folder As New TextBox With {.Width = 380}
    Private ReadOnly _file As New TextBox With {.Width = 380}
    Private ReadOnly _include As New TextBox With {.Width = 200, .Text = "*.*"}
    Private ReadOnly _exclude As New TextBox With {.Width = 200}
    Private ReadOnly _scope As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 300}
    Private ReadOnly _older As New NumericUpDown With {.Minimum = 0, .Maximum = 3650, .Width = 70}
    Private ReadOnly _emptyFolders As New CheckBox With {.AutoSize = True}
    Private ReadOnly _recycle As New CheckBox With {.AutoSize = True}
    Private ReadOnly _error As Label
    Private ReadOnly _id As String

    ''' <summary>The entry as filled in (after OK).</summary>
    Public Property Entry As CustomCleanEntry

    ''' <param name="e">Entry to edit, or Nothing for a new one.</param>
    ''' <param name="isNew">True when e is only a starting point (e.g. a dragged folder), not a saved entry.</param>
    Public Sub New(e As CustomCleanEntry, Optional isNew As Boolean = False)
        Text = If(e Is Nothing OrElse isNew, Lang.Tr("Add a folder or file"), Lang.Tr("Edit {0}", e.Name))
        Icon = UiTheme.AppIcon(32)
        Font = UiTheme.BodyFont
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterParent
        BackColor = UiTheme.Back
        _id = If(e IsNot Nothing AndAlso Not isNew, e.Id, "custom:" & Guid.NewGuid().ToString("N"))

        Dim grid As New TableLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 3, .BackColor = Color.Transparent}
        For i As Integer = 0 To 2
            grid.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Next
        Dim row = Sub(label As String, c As Control, extra As Control)
                      Dim l = UiTheme.MakeLabel(label)
                      l.Margin = New Padding(0, 8, 10, 0)
                      c.Margin = New Padding(0, 4, 6, 4)
                      grid.RowCount += 1
                      grid.Controls.Add(l, 0, grid.RowCount - 1)
                      grid.Controls.Add(c, 1, grid.RowCount - 1)
                      If extra IsNot Nothing Then
                          extra.Margin = New Padding(0, 4, 0, 4)
                          grid.Controls.Add(extra, 2, grid.RowCount - 1)
                      Else
                          grid.SetColumnSpan(c, 2)
                      End If
                  End Sub
        _isFolder.Text = Lang.Tr("Folder")
        _isFile.Text = Lang.Tr("File")
        Dim browseFolder As New FlatButton("...", ButtonKind.Neutral) With {.Width = 40, .Height = 28}
        Dim browseFile As New FlatButton("...", ButtonKind.Neutral) With {.Width = 40, .Height = 28}
        AddHandler browseFolder.Click, Sub() PickFolder()
        AddHandler browseFile.Click, Sub() PickFile()
        For Each n In ScopeNames
            _scope.Items.Add(Lang.Tr(n))
        Next
        _scope.SelectedIndex = 0
        _emptyFolders.Text = Lang.Tr("Also delete folders that end up empty")
        _recycle.Text = Lang.Tr("Move to the Recycle Bin instead of deleting")

        row(Lang.Tr("Name"), _name, Nothing)
        row("", _isFolder, Nothing)
        row(Lang.Tr("Folder"), _folder, browseFolder)
        row("", _isFile, Nothing)
        row(Lang.Tr("File"), _file, browseFile)
        Dim incHelp = UiTheme.MakeLabel(Lang.Tr("e.g. *.tmp|*.log"), True)
        Dim excHelp = UiTheme.MakeLabel(Lang.Tr("e.g. *.docx|*.pdf"), True)
        row(Lang.Tr("Delete files"), _include, incHelp)
        row(Lang.Tr("Keep files"), _exclude, excHelp)
        row(Lang.Tr("Where"), _scope, Nothing)
        Dim olderHelp = UiTheme.MakeLabel(Lang.Tr("days (0 = any age)"), True)
        row(Lang.Tr("Only files older than"), _older, olderHelp)
        row("", _emptyFolders, Nothing)
        row("", _recycle, Nothing)

        _error = UiTheme.MakeLabel("", True)
        _error.ForeColor = UiTheme.Danger
        _error.MaximumSize = New Size(560, 0)
        _error.AutoSize = True
        _error.Padding = New Padding(0, 6, 0, 0)

        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Top, .FlowDirection = FlowDirection.RightToLeft, .AutoSize = True,
                                                 .Padding = New Padding(0, 12, 0, 0), .BackColor = Color.Transparent}
        Dim ok As New FlatButton(Lang.Tr("OK"), ButtonKind.Primary)
        Dim cancel As New FlatButton(Lang.Tr("Cancel"), ButtonKind.Neutral) With {.Margin = New Padding(0, 0, 8, 0)}
        AddHandler ok.Click, Sub() Accept()
        AddHandler cancel.Click, Sub()
                                     DialogResult = DialogResult.Cancel
                                     Close()
                                 End Sub
        buttons.Controls.Add(ok)
        buttons.Controls.Add(cancel)

        DialogLayout.Arrange(Me, grid, _error, buttons)

        AddHandler _isFolder.CheckedChanged, Sub() UpdateEnabled()
        AddHandler _isFile.CheckedChanged, Sub() UpdateEnabled()
        AddHandler _folder.TextChanged, Sub()
                                            SuggestName(_folder.Text)
                                            UpdateEnabled()
                                        End Sub
        AddHandler _file.TextChanged, Sub() SuggestName(_file.Text)

        If e IsNot Nothing Then
            _name.Text = e.Name
            If e.IsFile Then
                _isFile.Checked = True
                _file.Text = e.Path
            Else
                _folder.Text = e.Path
            End If
            _include.Text = If(e.Include.Trim() = "", "*.*", e.Include)
            _exclude.Text = e.Exclude
            _scope.SelectedIndex = Math.Clamp(e.Scope, 0, 2)
            _older.Value = Math.Clamp(e.OlderThanDays, 0, 3650)
            _emptyFolders.Checked = e.DeleteEmptyFolders
            _recycle.Checked = e.UseRecycleBin
        End If
        _nameTouched = e IsNot Nothing AndAlso Not isNew
        UiTheme.Apply(Me)
        _error.ForeColor = UiTheme.Danger
        UpdateEnabled()
        AcceptButton = Nothing
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UiTheme.ApplyTitleBar(Me)
    End Sub

    Private _nameTouched As Boolean
    Private _settingName As Boolean

    ''' <summary>Fills the name from the folder/file until the user types a name of their own.</summary>
    Private Sub SuggestName(p As String)
        If _nameTouched Then Return
        Try
            _settingName = True
            _name.Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(p.Trim()))
        Catch
        Finally
            _settingName = False
        End Try
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        DialogLayout.ScaleForDpi(Me)
        MyBase.OnLoad(e)
        AddHandler _name.TextChanged, Sub()
                                          If Not _settingName Then _nameTouched = True
                                      End Sub
    End Sub

    Private Sub UpdateEnabled()
        Dim folder As Boolean = _isFolder.Checked
        For Each c As Control In {_folder, _include, _exclude, _scope, _emptyFolders}
            c.Enabled = folder
        Next
        _file.Enabled = Not folder
        ' a whole drive or a system folder: only named file types, and no folders are removed there
        Dim wide As Boolean = folder AndAlso _folder.Text.Trim() <> "" AndAlso CleanerCore.IsProtectedPath(_folder.Text.Trim())
        If wide Then _emptyFolders.Checked = False
        _emptyFolders.Enabled = folder AndAlso Not wide
        If wide AndAlso _error IsNot Nothing Then
            _error.ForeColor = UiTheme.SubText
            _error.Text = Lang.Tr("Whole drive or system folder: every subfolder is searched for the file types you name. Program, system and personal file types cannot be chosen.")
        ElseIf _error IsNot Nothing AndAlso _error.ForeColor = UiTheme.SubText Then
            _error.Text = ""
        End If
    End Sub

    Private Sub PickFolder()
        Using d As New FolderBrowserDialog With {.Description = Lang.Tr("Folder to clean"), .UseDescriptionForTitle = True}
            If Directory.Exists(_folder.Text) Then d.InitialDirectory = _folder.Text
            If d.ShowDialog(Me) = DialogResult.OK Then
                _folder.Text = d.SelectedPath
                _isFolder.Checked = True
            End If
        End Using
    End Sub

    Private Sub PickFile()
        Using d As New OpenFileDialog With {.Title = Lang.Tr("File to clean")}
            If d.ShowDialog(Me) = DialogResult.OK Then
                _file.Text = d.FileName
                _isFile.Checked = True
            End If
        End Using
    End Sub

    Private Sub Accept()
        _error.ForeColor = UiTheme.Danger
        Dim isFile As Boolean = _isFile.Checked
        Dim p As String = If(isFile, _file.Text, _folder.Text).Trim().Trim(""""c)
        Dim full As String
        Try
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))
        Catch
            full = ""
        End Try
        If p = "" OrElse Not Path.IsPathRooted(p) OrElse full = "" Then
            _error.Text = If(isFile, Lang.Tr("Choose a file."), Lang.Tr("Choose a folder."))
            Return
        End If
        If isFile AndAlso Not File.Exists(full) Then
            _error.Text = Lang.Tr("This file does not exist.")
            Return
        End If
        If isFile AndAlso CleanerCore.IsProtectedPath(full) Then
            _error.Text = Lang.Tr("Files inside Windows or Program Files cannot be added.")
            Return
        End If
        If Not isFile AndAlso Not Directory.Exists(full) Then
            _error.Text = Lang.Tr("This folder does not exist.")
            Return
        End If
        If Not isFile AndAlso CleanerCore.IsProtectedPath(full) Then
            Dim problem As String = CleanerCore.ProtectedFilterProblem(_include.Text)
            If problem <> "" Then
                _error.ForeColor = UiTheme.Danger
                _error.Text = If(problem.StartsWith("BAD|"),
                                 Lang.Tr("{0} cannot be deleted from a whole drive or a system folder. Name a specific file type, e.g. *.dmp|*.tmp.", problem.Substring(4)),
                                 Lang.Tr(problem))
                Return
            End If
            _emptyFolders.Checked = False
        End If
        Entry = New CustomCleanEntry With {
            .Id = _id, .Path = full, .IsFile = isFile,
            .Name = If(_name.Text.Trim() <> "", _name.Text.Trim(), Path.GetFileName(full)),
            .Include = If(_include.Text.Trim() = "", "*.*", _include.Text.Trim()), .Exclude = _exclude.Text.Trim(),
            .Scope = Math.Max(0, _scope.SelectedIndex), .OlderThanDays = CInt(_older.Value),
            .DeleteEmptyFolders = _emptyFolders.Checked, .UseRecycleBin = _recycle.Checked}
        DialogResult = DialogResult.OK
        Close()
    End Sub
End Class
