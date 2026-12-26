Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Duplicate Files Finder options: what counts as a duplicate, smallest size, file types, folders to skip.</summary>
Public Class DuplicateOptionsDialog
    Inherits Form

    Private ReadOnly _name As New CheckBox With {.AutoSize = True}
    Private ReadOnly _size As New CheckBox With {.AutoSize = True}
    Private ReadOnly _time As New CheckBox With {.AutoSize = True}
    Private ReadOnly _content As New CheckBox With {.AutoSize = True}
    Private ReadOnly _modeFiles As New RadioButton With {.AutoSize = True}
    Private ReadOnly _modeSimilar As New RadioButton With {.AutoSize = True}
    Private ReadOnly _level As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 260}
    Private ReadOnly _similarNote As Label
    Private ReadOnly _minKB As New NumericUpDown With {.Minimum = 0, .Maximum = 1024 * 1024, .Width = 90}
    Private ReadOnly _allFiles As New RadioButton With {.AutoSize = True}
    Private ReadOnly _onlyTypes As New RadioButton With {.AutoSize = True}
    Private ReadOnly _types As New CheckedListBox With {.Width = 520, .Height = 130, .CheckOnClick = True, .IntegralHeight = False, .BorderStyle = BorderStyle.FixedSingle}
    Private ReadOnly _other As New TextBox With {.Width = 300}
    Private ReadOnly _subfolders As New CheckBox With {.AutoSize = True}
    Private ReadOnly _exclude As New ListBox With {.Width = 420, .Height = 90, .IntegralHeight = False, .BorderStyle = BorderStyle.FixedSingle}
    Private ReadOnly _warn As Label
    Private ReadOnly _error As Label
    Private ReadOnly _flow As New FlowLayoutPanel With {.FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .BackColor = Color.Transparent}

    Private Function line(ParamArray cs As Control()) As FlowLayoutPanel
        Dim p As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = False, .Margin = New Padding(0, 2, 0, 2), .BackColor = Color.Transparent}
        For Each c In cs
            c.Margin = New Padding(0, 3, 18, 3)
            p.Controls.Add(c)
        Next
        _flow.Controls.Add(p)
        Return p
    End Function

    Public Sub New()
        Text = Lang.Tr("Duplicate Files Finder options")
        Icon = UiTheme.AppIcon(32)
        Font = UiTheme.BodyFont
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        StartPosition = FormStartPosition.CenterParent
        BackColor = UiTheme.Back

        Dim flow As FlowLayoutPanel = _flow
        Dim heading = Sub(t As String)
                          Dim l = UiTheme.MakeLabel(t, False, UiTheme.SectionFont)
                          l.Margin = New Padding(0, If(flow.Controls.Count = 0, 0, 14), 0, 4)
                          flow.Controls.Add(l)
                      End Sub
        heading(Lang.Tr("Files are duplicates when they have the same"))
        _content.Text = Lang.Tr("Content (slower, but only real copies)")
        _name.Text = Lang.Tr("Name")
        _size.Text = Lang.Tr("Size")
        _time.Text = Lang.Tr("Modified time")
        _modeFiles.Text = Lang.Tr("Identical files")
        _modeSimilar.Text = Lang.Tr("Similar pictures (resized, more compressed or rotated copies)")
        line(_modeFiles)
        Dim indent = Sub(p As Control) p.Margin = New Padding(22, p.Margin.Top, 0, p.Margin.Bottom)
        indent(line(_content))
        indent(line(_name, _size, _time))
        _warn = UiTheme.MakeLabel(Lang.Tr("Without Content, files that only share a name, size or time are listed too: they may be different files. Look before you remove them."), True)
        _warn.ForeColor = UiTheme.Warn
        _warn.MaximumSize = New Size(540, 0)
        _warn.AutoSize = True
        indent(_warn)
        flow.Controls.Add(_warn)
        line(_modeSimilar)
        For Each lv In {"Very close (the same photo saved again or resized)", "Close (recommended: also brighter, darker or with a date stamp)", "Loose (also black-and-white copies; check them)"}
            _level.Items.Add(Lang.Tr(lv))
        Next
        Dim levelLbl = UiTheme.MakeLabel(Lang.Tr("How alike:"))
        indent(line(levelLbl, _level))
        levelLbl.Margin = New Padding(0, 6, 6, 0)
        _similarNote = UiTheme.MakeLabel(Lang.Tr("Each picture is looked at in small and compared by shape and colour, so the same photo is found even when it was resized, saved with more compression, turned, made brighter or converted. Every copy is compared with the best one (most pixels), which stays unticked. Look at them in the preview before removing. Reads jpg, png, bmp, gif and tif."), True)
        _similarNote.MaximumSize = New Size(540, 0)
        _similarNote.AutoSize = True
        indent(_similarNote)
        flow.Controls.Add(_similarNote)

        heading(Lang.Tr("Size"))
        Dim kbLbl = UiTheme.MakeLabel(Lang.Tr("Skip files smaller than"))
        Dim kbUnit = UiTheme.MakeLabel(Lang.Tr("KB (0 = none)"))
        line(kbLbl, _minKB, kbUnit)
        kbLbl.Margin = New Padding(0, 6, 6, 0)
        kbUnit.Margin = New Padding(0, 6, 0, 0)

        heading(Lang.Tr("File types"))
        _allFiles.Text = Lang.Tr("All files")
        _onlyTypes.Text = Lang.Tr("Only these types")
        line(_allFiles, _onlyTypes)
        For Each g In DuplicateCore.FileTypeGroups
            _types.Items.Add(New TypeItem With {.Name = g.Name, .Extensions = g.Extensions})
        Next
        _types.Margin = New Padding(0, 4, 0, 4)
        flow.Controls.Add(_types)
        Dim otherLbl = UiTheme.MakeLabel(Lang.Tr("Other types:"))
        Dim otherHelp = UiTheme.MakeLabel(Lang.Tr("e.g. *.cbz; *.mobi"), True)
        line(otherLbl, _other, otherHelp)
        otherLbl.Margin = New Padding(0, 6, 6, 0)
        otherHelp.Margin = New Padding(0, 6, 0, 0)

        heading(Lang.Tr("Folders"))
        _subfolders.Text = Lang.Tr("Search all subfolders too")
        line(_subfolders)
        Dim skipLbl = UiTheme.MakeLabel(Lang.Tr("Skip these folders:"))
        skipLbl.Margin = New Padding(0, 8, 0, 2)
        flow.Controls.Add(skipLbl)
        Dim addEx As New FlatButton(Lang.Tr("Add"), ButtonKind.Neutral)
        Dim remEx As New FlatButton(Lang.Tr("Remove"), ButtonKind.Neutral)
        AddHandler addEx.Click, Sub() AddExclude()
        AddHandler remEx.Click, Sub()
                                    If _exclude.SelectedIndex >= 0 Then _exclude.Items.RemoveAt(_exclude.SelectedIndex)
                                End Sub
        Dim exButtons As New FlowLayoutPanel With {.FlowDirection = FlowDirection.TopDown, .AutoSize = True, .BackColor = Color.Transparent}
        addEx.Margin = New Padding(0, 0, 0, 6)
        exButtons.Controls.Add(addEx)
        exButtons.Controls.Add(remEx)
        line(_exclude, exButtons)

        _error = UiTheme.MakeLabel("", True)
        _error.MaximumSize = New Size(560, 0)
        _error.AutoSize = True
        _error.Padding = New Padding(0, 8, 0, 0)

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
        DialogLayout.Arrange(Me, flow, _error, buttons)

        ' current settings
        Dim s = AppSettings.Current
        _name.Checked = s.DuplicateSameName
        _size.Checked = s.DuplicateSameSize
        _time.Checked = s.DuplicateSameTime
        _content.Checked = s.DuplicateSameContent
        _modeSimilar.Checked = s.DuplicateSimilar
        _modeFiles.Checked = Not s.DuplicateSimilar
        _level.SelectedIndex = Math.Clamp(s.DuplicateSimilarLevel, 0, 2)
        _minKB.Value = Math.Clamp(s.DuplicateMinKB, 0, 1024 * 1024)
        _onlyTypes.Checked = s.DuplicateOnlyTypes
        _allFiles.Checked = Not s.DuplicateOnlyTypes
        For i As Integer = 0 To _types.Items.Count - 1
            _types.SetItemChecked(i, s.DuplicateTypeGroups.Contains(DirectCast(_types.Items(i), TypeItem).Name))
        Next
        _other.Text = s.DuplicateOtherTypes
        _subfolders.Checked = s.DuplicateSubfolders
        For Each x In s.DuplicateExclude
            _exclude.Items.Add(x)
        Next

        AddHandler _content.CheckedChanged, Sub() UpdateState()
        ' the two modes sit in different rows, so they are kept exclusive here
        AddHandler _modeFiles.CheckedChanged, Sub()
                                                  If _modeFiles.Checked Then _modeSimilar.Checked = False
                                                  UpdateState()
                                              End Sub
        AddHandler _modeSimilar.CheckedChanged, Sub()
                                                    If _modeSimilar.Checked Then _modeFiles.Checked = False
                                                    UpdateState()
                                                End Sub
        AddHandler _onlyTypes.CheckedChanged, Sub() UpdateState()
        UpdateState()
        UiTheme.Apply(Me)
        _warn.ForeColor = UiTheme.Warn
        _error.ForeColor = UiTheme.Danger
        FileDrop.Enable(_exclude, Sub(paths)
                                      For Each p In paths.Where(Function(x) Directory.Exists(x))
                                          AddExcludePath(p)
                                      Next
                                  End Sub)
    End Sub

    Private Class TypeItem
        Public Name As String
        Public Extensions As String
        Public Overrides Function ToString() As String
            Dim ext = DuplicateCore.ParseExtensions(Extensions)
            Dim shown As String = String.Join(", ", ext.Take(8)) & If(ext.Count > 8, ", ...", "")
            Return Lang.Tr(Name) & "   (" & shown & ")"
        End Function
    End Class

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UiTheme.ApplyTitleBar(Me)
    End Sub

    Private Sub UpdateState()
        ' the same content always means the same size
        Dim files As Boolean = Not _modeSimilar.Checked
        _content.Enabled = files
        _name.Enabled = files
        _time.Enabled = files
        _size.Enabled = files AndAlso Not _content.Checked
        If _content.Checked Then _size.Checked = True
        _warn.Visible = files AndAlso Not _content.Checked
        _level.Enabled = Not files
        _similarNote.Visible = Not files
        _types.Enabled = _onlyTypes.Checked
        _other.Enabled = _onlyTypes.Checked
    End Sub

    Private Sub AddExclude()
        Using d As New FolderBrowserDialog With {.Description = Lang.Tr("Folder to skip"), .UseDescriptionForTitle = True}
            If d.ShowDialog(Me) = DialogResult.OK Then AddExcludePath(d.SelectedPath)
        End Using
    End Sub

    Private Sub AddExcludePath(p As String)
        For Each x As String In _exclude.Items
            If x.Equals(p, StringComparison.OrdinalIgnoreCase) Then Return
        Next
        _exclude.Items.Add(p)
    End Sub

    Private Sub Accept()
        If Not _modeSimilar.Checked AndAlso Not (_content.Checked OrElse _name.Checked OrElse _size.Checked OrElse _time.Checked) Then
            _error.Text = Lang.Tr("Tick at least one of Content, Name, Size or Modified time.")
            Return
        End If
        If _onlyTypes.Checked AndAlso _types.CheckedItems.Count = 0 AndAlso DuplicateCore.ParseExtensions(_other.Text).Count = 0 Then
            _error.Text = Lang.Tr("Tick at least one file type, or choose All files.")
            Return
        End If
        Dim s = AppSettings.Current
        s.DuplicateSameContent = _content.Checked
        s.DuplicateSameName = _name.Checked
        s.DuplicateSameSize = _size.Checked AndAlso Not _content.Checked
        s.DuplicateSameTime = _time.Checked
        s.DuplicateMinKB = CInt(_minKB.Value)
        s.DuplicateOnlyTypes = _onlyTypes.Checked
        s.DuplicateTypeGroups = _types.CheckedItems.Cast(Of TypeItem)().Select(Function(t) t.Name).ToList()
        s.DuplicateOtherTypes = _other.Text.Trim()
        s.DuplicateExclude = _exclude.Items.Cast(Of String)().ToList()
        s.DuplicateSubfolders = _subfolders.Checked
        s.DuplicateSimilar = _modeSimilar.Checked
        s.DuplicateSimilarLevel = Math.Max(0, _level.SelectedIndex)
        s.Save()
        DialogResult = DialogResult.OK
        Close()
    End Sub
    Protected Overrides Sub OnLoad(e As EventArgs)
        DialogLayout.ScaleForDpi(Me)
        MyBase.OnLoad(e)
    End Sub
End Class
