Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' Software Update: newer versions of installed programs, through winget. Programs can be ignored for good or for one
''' version; failures are explained in plain words.
''' </summary>
Public Class UpdatesPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _output As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical,
                                                  .Dock = DockStyle.Fill, .Font = New Font("Consolas", 9.0F), .WordWrap = False}
    Private ReadOnly _updateSel As FlatButton
    Private ReadOnly _updateAll As FlatButton
    Private ReadOnly _ignore As FlatButton
    Private ReadOnly _skip As FlatButton
    Private ReadOnly _unignore As FlatButton
    Private ReadOnly _showIgnored As New CheckBox With {.AutoSize = True, .Margin = New Padding(6, 8, 8, 0)}
    Private ReadOnly _hideMicrosoft As New CheckBox With {.AutoSize = True, .Margin = New Padding(6, 8, 8, 0)}
    Private ReadOnly _tips As New ToolTip()
    Private _found As New List(Of WingetUpdate)
    Private _checked As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Software Update"), Lang.Tr("Checks your programs for newer versions with winget, Windows' own package manager, and installs them quietly."), ChrW(&HE895))
        AddButton(Lang.Tr("Check for updates"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf CheckUpdates)
        _updateSel = AddButton(Lang.Tr("Update ticked"), ButtonKind.Primary, ChrW(&HE896), AddressOf UpdateTicked)
        _updateAll = AddButton(Lang.Tr("Update all"), ButtonKind.Neutral, ChrW(&HE896), AddressOf UpdateAll)
        _ignore = AddButton(Lang.Tr("Ignore program"), ButtonKind.Neutral, ChrW(&HE711), AddressOf IgnoreSelected)
        _skip = AddButton(Lang.Tr("Skip this version"), ButtonKind.Neutral, ChrW(&HE893), AddressOf SkipSelected)
        _unignore = AddButton(Lang.Tr("Stop ignoring"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf UnignoreSelected)
        AddSelectButtons(Function() _list)
        _showIgnored.Text = Lang.Tr("Show ignored")
        Toolbar.Controls.Add(_showIgnored)
        _hideMicrosoft.Text = Lang.Tr("Hide Microsoft")
        _hideMicrosoft.Checked = AppSettings.Current.UpdatesHideMicrosoft
        Toolbar.Controls.Add(_hideMicrosoft)
        AddHandler _showIgnored.CheckedChanged, Sub() Fill()
        AddHandler _hideMicrosoft.CheckedChanged, Sub()
                                                      AppSettings.Current.UpdatesHideMicrosoft = _hideMicrosoft.Checked
                                                      AppSettings.Current.Save()
                                                      Fill()
                                                  End Sub
        DisableWhileBusy(_showIgnored, _hideMicrosoft)
        _tips.SetToolTip(_ignore, Lang.Tr("Select a program in the list (or right-click it): Nipsis will never update it."))
        _tips.SetToolTip(_skip, Lang.Tr("Select a program in the list (or right-click it): this version is skipped; newer ones are offered again."))
        _tips.SetToolTip(_unignore, Lang.Tr("Tick Show ignored, select an ignored program and press this to offer its updates again."))
        _tips.SetToolTip(_hideMicrosoft, Lang.Tr("Microsoft programs (runtimes, Visual C++, .NET...) are usually updated by Windows Update or their own installers."))
        For Each b In {_updateSel, _updateAll, _ignore, _skip, _unignore}
            b.Enabled = False
        Next

        _list = MakeList("Program|260", "Id|230", "Installed|110", "Available|110", "Status|150")
        _list.CheckBoxes = True
        _list.ShowItemToolTips = True
        ' right-click: the same actions for the row under the mouse
        Dim menu As New ContextMenuStrip With {.Font = UiTheme.BodyFont}
        Dim mIgnore = menu.Items.Add(Lang.Tr("Ignore program (never update)"), Nothing, Sub() IgnoreSelected())
        Dim mSkip = menu.Items.Add(Lang.Tr("Skip this version"), Nothing, Sub() SkipSelected())
        Dim mUn = menu.Items.Add(Lang.Tr("Stop ignoring"), Nothing, Sub() UnignoreSelected())
        AddHandler menu.Opening, Sub(sender, e)
                                     Dim sel = SelectedUpdates()
                                     If sel.Count = 0 OrElse IsBusy Then
                                         e.Cancel = True
                                         Return
                                     End If
                                     mIgnore.Enabled = sel.Any(Function(u) Not IsIgnored(u))
                                     mSkip.Enabled = sel.Any(Function(u) Not IsIgnored(u))
                                     mUn.Enabled = sel.Any(Function(u) IsIgnored(u))
                                 End Sub
        AddHandler _list.MouseDown, Sub(sender, e)
                                        If e.Button <> MouseButtons.Right Then Return
                                        Dim hit = _list.HitTest(e.Location).Item
                                        If hit IsNot Nothing AndAlso Not hit.Selected Then
                                            _list.SelectedItems.Clear()
                                            hit.Selected = True
                                        End If
                                    End Sub
        UiTheme.StyleMenu(menu)
        _list.ContextMenuStrip = menu
        AddHandler _list.ItemChecked, Sub() UpdateButtons()
        AddHandler _list.SelectedIndexChanged, Sub() UpdateButtons()

        Dim split As New SplitContainer With {.Dock = DockStyle.Fill, .Orientation = Orientation.Horizontal, .SplitterWidth = 8}
        split.Panel1.Controls.Add(Framed(_list))
        split.Panel2.Controls.Add(Framed(_output))
        split.Panel1.BackColor = Color.Transparent
        split.Panel2.BackColor = Color.Transparent
        AddHandler split.HandleCreated, Sub()
                                            Try
                                                split.SplitterDistance = CInt(split.Height * 0.68)
                                            Catch
                                            End Try
                                        End Sub
        Body.Controls.Add(split)
    End Sub

    Public Overrides Sub OnShown()
        If Not _checked Then CheckUpdates()
    End Sub

    ' ---------- ignored / skipped ----------

    Private Shared Function IsIgnored(u As WingetUpdate) As Boolean
        Dim s = AppSettings.Current
        If s.WingetIgnored.Contains(u.Id, StringComparer.OrdinalIgnoreCase) Then Return True
        Dim v As String = Nothing
        Return s.WingetSkipped.TryGetValue(u.Id, v) AndAlso v = u.Available
    End Function

    ''' <summary>A Microsoft program while "Hide Microsoft" is on.</summary>
    Private Shared Function IsHiddenMicrosoft(u As WingetUpdate) As Boolean
        Return AppSettings.Current.UpdatesHideMicrosoft AndAlso WingetCore.IsMicrosoft(u)
    End Function

    ''' <summary>Left out of Update all and of the ticks: ignored, skipped or a hidden Microsoft program.</summary>
    Private Shared Function IsExcluded(u As WingetUpdate) As Boolean
        Return IsIgnored(u) OrElse IsHiddenMicrosoft(u)
    End Function

    Private Shared Function StatusText(u As WingetUpdate) As String
        Dim s = AppSettings.Current
        If s.WingetIgnored.Contains(u.Id, StringComparer.OrdinalIgnoreCase) Then Return Lang.Tr("Ignored")
        Dim v As String = Nothing
        If s.WingetSkipped.TryGetValue(u.Id, v) AndAlso v = u.Available Then Return Lang.Tr("This version skipped")
        If u.IdTruncated Then Return Lang.Tr("Only with Update all")
        Return ""
    End Function

    Private Function SelectedUpdates() As List(Of WingetUpdate)
        Return _list.SelectedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing AndAlso TypeOf i.Tag Is WingetUpdate).
                    Select(Function(i) DirectCast(i.Tag, WingetUpdate)).ToList()
    End Function

    Private Function TickedUpdates() As List(Of WingetUpdate)
        Return _list.CheckedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing AndAlso TypeOf i.Tag Is WingetUpdate).
                    Select(Function(i) DirectCast(i.Tag, WingetUpdate)).Where(Function(u) Not u.IdTruncated AndAlso Not IsExcluded(u)).ToList()
    End Function

    Private Sub UpdateButtons()
        If IsBusy Then Return
        Dim sel = SelectedUpdates()
        _updateSel.Enabled = TickedUpdates().Count > 0
        _updateAll.Enabled = _found.Any(Function(u) Not IsExcluded(u))
        _ignore.Enabled = sel.Any(Function(u) Not IsIgnored(u))
        _skip.Enabled = sel.Any(Function(u) Not IsIgnored(u))
        _unignore.Enabled = sel.Any(Function(u) IsIgnored(u))
    End Sub

    Private Sub IgnoreSelected()
        Dim s = AppSettings.Current
        For Each u In SelectedUpdates()
            If Not s.WingetIgnored.Contains(u.Id, StringComparer.OrdinalIgnoreCase) Then s.WingetIgnored.Add(u.Id)
        Next
        s.Save()
        Fill()
    End Sub

    Private Sub SkipSelected()
        Dim s = AppSettings.Current
        For Each u In SelectedUpdates()
            s.WingetSkipped(u.Id) = u.Available
        Next
        s.Save()
        Fill()
    End Sub

    Private Sub UnignoreSelected()
        Dim s = AppSettings.Current
        For Each u In SelectedUpdates()
            s.WingetIgnored.RemoveAll(Function(x) x.Equals(u.Id, StringComparison.OrdinalIgnoreCase))
            s.WingetSkipped.Remove(u.Id)
        Next
        s.Save()
        Fill()
    End Sub

    ' ---------- list ----------

    Private Sub AppendOutput(line As String)
        If InvokeRequired Then
            BeginInvoke(Sub() AppendOutput(line))
            Return
        End If
        ' winget's progress bars are redrawn with \r and block characters; keep the log readable
        Dim t As String = line.Replace(vbCr, "").Trim()
        If t = "" OrElse t.All(Function(c) "-\|/█▒ ".Contains(c)) Then Return
        _output.AppendText(t & Environment.NewLine)
    End Sub

    Private Async Sub CheckUpdates()
        _checked = True
        Dim found As List(Of WingetUpdate) = Nothing
        _output.Clear()
        Dim ok = Await RunAsync(Sub(ct)
                                    SetProgress(-1)
                                    found = WingetCore.ListUpdatesAsync(ct).GetAwaiter().GetResult()
                                End Sub, Lang.Tr("Asking winget for updates (this can take a minute)..."))
        If Not ok Then Return
        _found = found
        Fill()
    End Sub

    Private Sub Fill()
        _list.BeginUpdate()
        _list.Items.Clear()
        Dim ignoredCount As Integer = 0
        Dim microsoftCount As Integer = 0
        For Each u In _found
            Dim ignored As Boolean = IsIgnored(u)
            If ignored Then ignoredCount += 1
            If ignored AndAlso Not _showIgnored.Checked Then Continue For
            If Not ignored AndAlso IsHiddenMicrosoft(u) Then
                microsoftCount += 1
                Continue For
            End If
            Dim it As New ListViewItem(u.Name) With {.Tag = u, .Checked = Not u.IdTruncated AndAlso Not ignored}
            it.SubItems.Add(u.Id)
            it.SubItems.Add(u.Version)
            it.SubItems.Add(u.Available)
            it.SubItems.Add(StatusText(u))
            If ignored Then
                it.ForeColor = UiTheme.SubText
                it.ToolTipText = Lang.Tr("Ignored: Nipsis does not update this one.")
            ElseIf u.IdTruncated Then
                it.ForeColor = UiTheme.SubText
                it.ToolTipText = Lang.Tr("This one can only be updated with Update all.")
            End If
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        Dim pending As Integer = _found.Count - ignoredCount - microsoftCount
        Dim parts As New List(Of String)
        parts.Add(If(pending = 0, Lang.Tr("No updates to install."), Lang.Tr("{0} update(s) available.", pending)))
        If ignoredCount > 0 Then parts.Add(Lang.Tr("{0} ignored.", ignoredCount))
        If microsoftCount > 0 Then parts.Add(Lang.Tr("{0} Microsoft hidden.", microsoftCount))
        If pending > 0 Then parts.Add(Lang.Tr("To ignore one, select it and press Ignore program, or right-click it."))
        SetStatus(String.Join("  ", parts), If(pending = 0, UiTheme.Good, UiTheme.Accent))
        UpdateButtons()
    End Sub

    ' ---------- installing ----------

    ''' <summary>Installs the updates one by one; returns name -> plain reason for each that failed.</summary>
    Private Function InstallEach(list As List(Of WingetUpdate), ct As Threading.CancellationToken) As List(Of String)
        Dim failed As New List(Of String)
        Dim n As Integer = 0
        For Each u In list
            n += 1
            SetStatus(Lang.Tr("Updating {0} ({1} of {2})...", u.Name, n, list.Count))
            SetProgress((n - 1) * 100 \ Math.Max(1, list.Count))
            AppendOutput("> " & u.Name)
            Dim r = WingetCore.RunAsync(WingetCore.UpgradeArgs(u.Id), AddressOf AppendOutput, ct).GetAwaiter().GetResult()
            Log.Write("winget upgrade " & u.Id & " -> exit code " & r.ExitCode)
            If r.ExitCode <> 0 Then
                Dim why As String = WingetErrors.Describe(r.ExitCode)
                Dim text As String = u.Name & ": " & If(why <> "", Lang.Tr(why), Lang.Tr("error {0}", "0x" & r.ExitCode.ToString("X8")))
                failed.Add(text)
                AppendOutput("! " & text)
            End If
        Next
        Return failed
    End Function

    Private Async Sub UpdateTicked()
        Dim ids = TickedUpdates()
        If ids.Count = 0 Then Return
        If Not Confirm(Lang.Tr("Install {0} update(s)? Close the programs being updated first.", ids.Count)) Then Return
        Await RunInstall(ids)
    End Sub

    ''' <summary>Every update that is not ignored. Ones winget showed with a shortened id cannot be named, so they are left out when anything is ignored.</summary>
    Private Async Sub UpdateAll()
        Dim pending = _found.Where(Function(u) Not IsExcluded(u)).ToList()
        If pending.Count = 0 Then Return
        If Not Confirm(Lang.Tr("Install every available update? Close your other programs first.")) Then Return
        Dim anyIgnored As Boolean = _found.Any(Function(u) IsExcluded(u))
        If Not anyIgnored AndAlso pending.Any(Function(u) u.IdTruncated) Then
            ' nothing ignored: winget can do them all itself, including the shortened ids
            _output.Clear()
            Dim code As Integer = 0
            Dim ok = Await RunAsync(Sub(ct)
                                        Dim r = WingetCore.RunAsync(WingetCore.UpgradeAllArgs(), AddressOf AppendOutput, ct).GetAwaiter().GetResult()
                                        code = r.ExitCode
                                        Log.Write("winget upgrade --all -> exit code " & r.ExitCode)
                                    End Sub, Lang.Tr("Installing all updates..."))
            If ok Then
                SetStatus(If(code = 0, Lang.Tr("All updates were installed."), Lang.Tr("Some updates could not be installed; see the log below.")), If(code = 0, UiTheme.Good, UiTheme.Warn))
                CheckUpdatesQuiet()
            End If
            Return
        End If
        Await RunInstall(pending.Where(Function(u) Not u.IdTruncated).ToList())
    End Sub

    Private Async Function RunInstall(list As List(Of WingetUpdate)) As Threading.Tasks.Task
        Dim failed As New List(Of String)
        _output.Clear()
        Dim ok = Await RunAsync(Sub(ct) failed = InstallEach(list, ct), Lang.Tr("Installing updates..."))
        If ok Then
            If failed.Count = 0 Then
                SetStatus(Lang.Tr("All updates were installed."), UiTheme.Good)
            Else
                SetStatus(Lang.Tr("These could not be updated: {0}", String.Join("  |  ", failed)), UiTheme.Warn)
            End If
            CheckUpdatesQuiet()
        End If
    End Function

    ''' <summary>Refreshes the list after installing, keeping the status message.</summary>
    Private Async Sub CheckUpdatesQuiet()
        Dim found As List(Of WingetUpdate) = Nothing
        Try
            found = Await WingetCore.ListUpdatesAsync()
        Catch
            Return
        End Try
        Dim keep As New HashSet(Of String)(found.Select(Function(u) u.Id), StringComparer.OrdinalIgnoreCase)
        _found = _found.Where(Function(u) keep.Contains(u.Id)).ToList()
        For Each it In _list.Items.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).ToList()
            If Not keep.Contains(DirectCast(it.Tag, WingetUpdate).Id) Then _list.Items.Remove(it)
        Next
        UpdateButtons()
    End Sub
End Class
