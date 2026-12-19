Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' Uninstall Manager: programs, Store apps and Windows updates in lists on the left (all, recently installed, large,
''' rarely used and more), with icons, a details panel, the program's own uninstaller, a forced removal for broken
''' programs, and a search for what they left behind.
''' </summary>
Public Class UninstallPage
    Inherits ToolPage

    Private ReadOnly _list As DoubleBufferedListView
    Private ReadOnly _search As New TextBox With {.Width = 220, .Margin = New Padding(6, 6, 8, 0)}
    Private ReadOnly _batch As New CheckBox With {.AutoSize = True, .Margin = New Padding(6, 9, 8, 0)}
    Private ReadOnly _uninstall As FlatButton
    Private ReadOnly _force As FlatButton
    Private ReadOnly _leftovers As FlatButton
    Private ReadOnly _removeEntry As FlatButton
    Private ReadOnly _open As FlatButton
    Private ReadOnly _categories As New Dictionary(Of ProgramCategory, NavButton)
    Private _category As ProgramCategory = ProgramCategory.All
    Private _all As New List(Of InstalledProgram)
    Private ReadOnly _rows As New Dictionary(Of InstalledProgram, ListViewItem)
    Private ReadOnly _icons As New ImageList With {.ColorDepth = ColorDepth.Depth32Bit}
    Private ReadOnly _iconIndex As New Dictionary(Of InstalledProgram, Integer)
    Private _background As CancellationTokenSource
    Private _loaded As Boolean

    ' details of the selected program
    Private ReadOnly _details As New Panel With {.Dock = DockStyle.Fill, .Padding = New Padding(14, 8, 14, 8)}
    Private ReadOnly _bigIcon As New PictureBox With {.SizeMode = PictureBoxSizeMode.Zoom, .Width = 40, .Height = 40}
    Private ReadOnly _dName As Label
    Private ReadOnly _dPublisher As Label
    Private ReadOnly _dInfo As Label
    Private ReadOnly _dCommand As Label
    Private ReadOnly _dUninstall As FlatButton
    Private ReadOnly _dEmpty As Label
    Private ReadOnly _dContent As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}

    Public Sub New()
        MyBase.New(Lang.Tr("Uninstall Manager"), Lang.Tr("Removes programs with their own uninstaller, then finds the folders and registry entries they left behind. Folders go to the Recycle Bin and registry entries are backed up first."), ChrW(&HE74D))
        _uninstall = AddButton(Lang.Tr("Uninstall"), ButtonKind.Danger, ChrW(&HE74D), AddressOf UninstallSelected)
        _force = AddButton(Lang.Tr("Force uninstall"), ButtonKind.Neutral, ChrW(&HE945), AddressOf ForceUninstall)
        _leftovers = AddButton(Lang.Tr("Find leftovers"), ButtonKind.Neutral, ChrW(&HE721), AddressOf LeftoversSelected)
        _removeEntry = AddButton(Lang.Tr("Remove entry"), ButtonKind.Neutral, ChrW(&HE711), AddressOf RemoveEntry)
        _open = AddButton(Lang.Tr("Open location"), ButtonKind.Neutral, ChrW(&HE838), Sub()
                                                                                       Dim p = Selected().FirstOrDefault()
                                                                                       If p IsNot Nothing AndAlso p.InstallLocation <> "" Then OpenInExplorer(p.InstallLocation)
                                                                                   End Sub)
        AddButton(Lang.Tr("Refresh"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf LoadList)
        _batch.Text = Lang.Tr("Batch uninstall")
        Toolbar.Controls.Add(_batch)
        _search.PlaceholderText = Lang.Tr("Search programs")
        Toolbar.Controls.Add(_search)
        AddHandler _search.TextChanged, Sub() Fill()
        AddHandler _batch.CheckedChanged, Sub()
                                              If Not _batch.Checked Then
                                                  For Each it As ListViewItem In _list.Items
                                                      it.Checked = False
                                                  Next
                                              End If
                                              _list.CheckBoxes = _batch.Checked
                                              UpdateButtons()
                                          End Sub
        DisableWhileBusy(_search, _batch)

        ' the lists on the left
        Dim pane As New Panel With {.Dock = DockStyle.Left, .Width = 236, .Padding = New Padding(0, 0, 10, 0), .BackColor = Color.Transparent}
        Dim cats = {(ProgramCategory.All, "All programs", ChrW(&HE71D)), (ProgramCategory.Recent, "Recently installed", ChrW(&HE823)),
                    (ProgramCategory.Large, "Large programs", ChrW(&HEDA2)), (ProgramCategory.RarelyUsed, "Rarely used", ChrW(&HE916)),
                    (ProgramCategory.StoreApps, "Windows apps", ChrW(&HE719)), (ProgramCategory.Updates, "Windows updates", ChrW(&HE895)),
                    (ProgramCategory.Components, "System components", ChrW(&HE950))}
        Dim hint = UiTheme.MakeLabel(Lang.Tr("Rarely used: not started for {0} days, as far as Windows remembers.", UninstallCore.RarelyUsedDays), True)
        hint.AutoSize = False
        hint.Dock = DockStyle.Top
        hint.Height = 60
        hint.Padding = New Padding(14, 10, 4, 0)
        pane.Controls.Add(hint)
        For Each c In cats.Reverse()
            Dim b As New NavButton(Lang.Tr(c.Item2), c.Item3) With {.Dock = DockStyle.Top, .Height = 38, .PaneColor = UiTheme.Back, .Font = UiTheme.BodyFont}
            Dim cat As ProgramCategory = c.Item1
            AddHandler b.Click, Sub() SelectCategory(cat)
            _categories(cat) = b
            pane.Controls.Add(b)
        Next
        _categories(ProgramCategory.All).Selected = True

        _list = DirectCast(MakeList("Name|260", "Publisher|170", "Installed on|100|r", "Size|85|r", "Version|105", "Last used|100|r"), DoubleBufferedListView)
        _list.MultiSelect = True
        _list.ShowItemToolTips = True
        _list.SmallImageList = _icons
        _list.BadgeFor = Function(it)
                             Dim p = TryCast(it.Tag, InstalledProgram)
                             Return If(p IsNot Nothing AndAlso UninstallCore.IsNew(p, Date.Now), Lang.Tr("New!"), Nothing)
                         End Function
        AddHandler _list.SelectedIndexChanged, Sub()
                                                   UpdateButtons()
                                                   ShowDetails()
                                               End Sub
        AddHandler _list.ItemChecked, Sub() UpdateButtons()
        AddHandler _list.DoubleClick, Sub()
                                          ' in batch mode a double-click only ticks
                                          If Not IsBusy AndAlso Not _list.CheckBoxes Then UninstallSelected()
                                      End Sub
        AddHandler _list.KeyDown, Sub(s, e)
                                      If e.KeyCode = Keys.Delete AndAlso Not IsBusy Then UninstallSelected()
                                  End Sub

        ' details panel: icon | name, publisher, facts, uninstall command | big button
        _dName = UiTheme.MakeLabel("", False, New Font("Segoe UI Semibold", 11.5F))
        _dPublisher = UiTheme.MakeLabel("", True)
        _dInfo = UiTheme.MakeLabel("")
        _dCommand = UiTheme.MakeLabel("", True)
        _dEmpty = UiTheme.MakeLabel(Lang.Tr("Select a program to see its details."), True)
        _dEmpty.AutoSize = False
        _dEmpty.Dock = DockStyle.Fill
        _dEmpty.TextAlign = ContentAlignment.MiddleCenter
        _dUninstall = New FlatButton(Lang.Tr("Uninstall this program"), ButtonKind.Danger, ChrW(&HE74D)) With {.Height = 40}
        AddHandler _dUninstall.Click, Sub()
                                          If Not IsBusy Then UninstallSelected()
                                      End Sub
        Dim text As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 4, .BackColor = Color.Transparent, .Margin = New Padding(0)}
        For Each l In {_dName, _dPublisher, _dInfo, _dCommand}
            l.AutoSize = False
            l.AutoEllipsis = True
            l.Dock = DockStyle.Fill
            l.Margin = New Padding(0)
            l.TextAlign = ContentAlignment.MiddleLeft
            text.Controls.Add(l)
        Next
        For Each pct In {30.0F, 20.0F, 28.0F, 22.0F}
            text.RowStyles.Add(New RowStyle(SizeType.Percent, pct))
        Next
        Dim iconHolder As New Panel With {.Dock = DockStyle.Left, .Width = 60, .BackColor = Color.Transparent}
        iconHolder.Controls.Add(_bigIcon)
        AddHandler iconHolder.Resize, Sub() _bigIcon.Location = New Point(0, Math.Max(0, (iconHolder.Height - _bigIcon.Height) \ 2))
        Dim btnHolder As New Panel With {.Dock = DockStyle.Right, .Width = 230, .BackColor = Color.Transparent}
        btnHolder.Controls.Add(_dUninstall)
        AddHandler btnHolder.Resize, Sub() _dUninstall.Location = New Point(Math.Max(0, btnHolder.Width - _dUninstall.Width), Math.Max(0, (btnHolder.Height - _dUninstall.Height) \ 2))
        ' the facts and "nothing selected" take turns filling the panel
        _dContent.Controls.Add(text)
        _dContent.Controls.Add(btnHolder)
        _dContent.Controls.Add(iconHolder)
        _details.Controls.Add(_dContent)
        _details.Controls.Add(_dEmpty)
        _dContent.Visible = False

        Dim detailsFrame As New BorderPanel With {.Dock = DockStyle.Bottom, .Height = 112, .Padding = New Padding(1)}
        detailsFrame.Controls.Add(_details)
        Dim gap As New Panel With {.Dock = DockStyle.Bottom, .Height = 8, .BackColor = Color.Transparent}
        Dim right As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}
        right.Controls.Add(Framed(_list))
        right.Controls.Add(gap)
        right.Controls.Add(detailsFrame)
        Body.Controls.Add(right)
        Body.Controls.Add(pane)
        UpdateButtons()
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        If _icons.Images.Count = 0 Then
            Dim px As Integer = CInt(20 * DeviceDpi / 96.0)
            _icons.ImageSize = New Size(px, px)
        End If
        Dim big As Integer = CInt(40 * DeviceDpi / 96.0)
        _bigIcon.Size = New Size(big, big)
        _dUninstall.Width = Math.Max(_dUninstall.Width, CInt(200 * DeviceDpi / 96.0))
    End Sub

    Public Overrides Sub OnShown()
        If Not _loaded Then LoadList()
    End Sub

    Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
        _background?.Cancel()
        MyBase.OnHandleDestroyed(e)
    End Sub

    Private Function Selected() As List(Of InstalledProgram)
        Return _list.SelectedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).Select(Function(i) DirectCast(i.Tag, InstalledProgram)).ToList()
    End Function

    ''' <summary>What Uninstall works on: the ticked programs in batch mode, else the selected ones.</summary>
    Private Function Targets() As List(Of InstalledProgram)
        If _list.CheckBoxes Then
            Dim ticked = _list.CheckedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).Select(Function(i) DirectCast(i.Tag, InstalledProgram)).ToList()
            If ticked.Count > 0 Then Return ticked
        End If
        Return Selected()
    End Function

    Private Sub UpdateButtons()
        If IsBusy Then Return
        Dim sel = Selected()
        Dim one As InstalledProgram = If(sel.Count = 1, sel(0), Nothing)
        Dim ticked As Integer = If(_list.CheckBoxes, _list.CheckedItems.Count, 0)
        _uninstall.Enabled = Targets().Count > 0
        _uninstall.Text = If(ticked > 0, Lang.Tr("Uninstall ticked ({0})", ticked), Lang.Tr("Uninstall"))
        Dim desktop As Boolean = one IsNot Nothing AndAlso (one.Kind = ProgramKind.Program OrElse one.Kind = ProgramKind.Component)
        _force.Enabled = desktop
        _leftovers.Enabled = desktop
        _removeEntry.Enabled = one IsNot Nothing AndAlso one.KeyPath <> "" AndAlso one.Hive <> ""
        _open.Enabled = one IsNot Nothing AndAlso one.InstallLocation <> "" AndAlso IO.Directory.Exists(one.InstallLocation)
        _dUninstall.Enabled = one IsNot Nothing
    End Sub

    Private Async Sub LoadList()
        _loaded = True
        _background?.Cancel()
        Dim all As List(Of InstalledProgram) = Nothing
        If Not Await RunAsync(Sub(ct) all = UninstallCore.LoadEverything(), Lang.Tr("Reading installed programs...")) Then Return
        _all = all
        _list.Items.Clear()
        _rows.Clear()
        _icons.Images.Clear()
        _iconIndex.Clear()
        _icons.Images.Add(ProgramIcons.Placeholder(_icons.ImageSize.Width))
        UpdateCounts()
        Fill()
        StartBackground()
    End Sub

    ''' <summary>Loads the icons, then measures the programs that did not report a size; the list updates as they come.</summary>
    Private Sub StartBackground()
        Dim cts As New CancellationTokenSource()
        _background = cts
        Dim ct = cts.Token
        Dim programs = _all.ToList()
        Dim px As Integer = _icons.ImageSize.Width
        Task.Run(Sub()
                     Try
                         Dim batch As New List(Of (InstalledProgram, Bitmap))
                         For Each p In programs
                             If ct.IsCancellationRequested Then Return
                             Dim b = ProgramIcons.Load(p, px)
                             If b IsNot Nothing Then batch.Add((p, b))
                             If batch.Count >= 20 Then
                                 Dim send = batch.ToList()
                                 batch.Clear()
                                 Post(Sub() AddIcons(send, ct))
                             End If
                         Next
                         Dim last = batch.ToList()
                         Post(Sub() AddIcons(last, ct))
                         For Each p In programs.Where(Function(x) UninstallCore.CanMeasure(x))
                             If ct.IsCancellationRequested Then Return
                             Dim size As Long = UninstallCore.FolderSize(p.InstallLocation, ct)
                             If size > 0 Then
                                 Dim prog = p
                                 Post(Sub()
                                          If ct.IsCancellationRequested Then Return
                                          prog.SizeBytes = size
                                          prog.SizeMeasured = True
                                          UpdateRow(prog)
                                      End Sub)
                             End If
                         Next
                         Post(Sub()
                                  If ct.IsCancellationRequested Then Return
                                  UpdateCounts()
                                  If _category = ProgramCategory.Large Then Fill()
                              End Sub)
                     Catch ex As OperationCanceledException
                     Catch ex As Exception
                         Log.Write("Uninstall Manager background work failed", ex)
                     End Try
                 End Sub)
    End Sub

    Private Sub Post(a As Action)
        Try
            If IsHandleCreated AndAlso Not IsDisposed Then BeginInvoke(a)
        Catch ex As InvalidOperationException
        End Try
    End Sub

    Private Sub AddIcons(items As List(Of (InstalledProgram, Bitmap)), ct As CancellationToken)
        If ct.IsCancellationRequested Then Return
        For Each x In items
            _icons.Images.Add(x.Item2)
            x.Item2.Dispose()                                  ' the image list keeps its own copy
            _iconIndex(x.Item1) = _icons.Images.Count - 1
            Dim it As ListViewItem = Nothing
            If _rows.TryGetValue(x.Item1, it) Then it.ImageIndex = _iconIndex(x.Item1)
        Next
        _list.Invalidate()
    End Sub

    Private Sub SelectCategory(c As ProgramCategory)
        _category = c
        For Each kv In _categories
            kv.Value.Selected = kv.Key = c
        Next
        _list.ResetSort()
        Fill()
    End Sub

    Private Sub UpdateCounts()
        Dim now As Date = Date.Now
        For Each kv In _categories
            Dim cat = kv.Key
            kv.Value.Count = Fmt.Number(_all.LongCount(Function(p) UninstallCore.InCategory(p, cat, now)))
        Next
    End Sub

    Private Function Ordered(items As IEnumerable(Of InstalledProgram)) As IEnumerable(Of InstalledProgram)
        Select Case _category
            Case ProgramCategory.Recent : Return items.OrderByDescending(Function(p) p.InstallDate).ThenBy(Function(p) p.Name, StringComparer.CurrentCultureIgnoreCase)
            Case ProgramCategory.Large : Return items.OrderByDescending(Function(p) p.SizeBytes)
            Case ProgramCategory.RarelyUsed : Return items.OrderBy(Function(p) p.LastUsed)
            Case ProgramCategory.Updates : Return items.OrderByDescending(Function(p) p.InstallDate)
            Case Else : Return items.OrderBy(Function(p) p.Name, StringComparer.CurrentCultureIgnoreCase)
        End Select
    End Function

    Private Sub Fill()
        Dim q As String = _search.Text.Trim()
        Dim now As Date = Date.Now
        Dim keep As New HashSet(Of InstalledProgram)(Selected())
        Dim shown = Ordered(_all.Where(Function(p) UninstallCore.InCategory(p, _category, now)).
                                 Where(Function(p) q = "" OrElse p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) OrElse
                                                                 p.Publisher.Contains(q, StringComparison.CurrentCultureIgnoreCase))).ToList()
        _list.BeginUpdate()
        _list.Items.Clear()
        _rows.Clear()
        Dim items As New List(Of ListViewItem)
        For Each p In shown
            Dim it As New ListViewItem(p.Name) With {.Tag = p, .ImageIndex = If(_iconIndex.ContainsKey(p), _iconIndex(p), 0)}
            it.SubItems.Add(p.Publisher)
            it.SubItems.Add("")
            it.SubItems.Add("")
            it.SubItems.Add(p.Version)
            it.SubItems.Add("")
            FillCells(it, p)
            If p.Kind = ProgramKind.Component Then it.ForeColor = UiTheme.SubText
            _rows(p) = it
            items.Add(it)
        Next
        _list.Items.AddRange(items.ToArray())
        For Each it In items
            If keep.Contains(DirectCast(it.Tag, InstalledProgram)) Then it.Selected = True
        Next
        _list.EndUpdate()
        Dim total As Long = shown.Sum(Function(p) p.SizeBytes)
        SetStatus(Lang.Tr("{0} in this list ({1}); {2} in total.", Fmt.Number(shown.Count), Fmt.Bytes(total), Fmt.Number(_all.Count)))
        UpdateButtons()
        ShowDetails()
    End Sub

    Private Shared Function DateText(d As Date?) As String
        Return If(d.HasValue, d.Value.ToShortDateString(), "")
    End Function

    Private Sub FillCells(it As ListViewItem, p As InstalledProgram)
        it.SubItems(2) = New ListViewItem.ListViewSubItem(it, DateText(p.InstallDate)) With {.Tag = If(p.InstallDate, Date.MinValue)}
        it.SubItems(3) = New ListViewItem.ListViewSubItem(it, If(p.SizeBytes > 0, Fmt.Bytes(p.SizeBytes), "")) With {.Tag = p.SizeBytes}
        it.SubItems(5) = New ListViewItem.ListViewSubItem(it, DateText(p.LastUsed)) With {.Tag = If(p.LastUsed, Date.MinValue)}
        it.ToolTipText = p.Name & If(p.InstallLocation <> "", Environment.NewLine & p.InstallLocation, "")
    End Sub

    Private Sub UpdateRow(p As InstalledProgram)
        Dim it As ListViewItem = Nothing
        If _rows.TryGetValue(p, it) AndAlso it.ListView IsNot Nothing Then
            FillCells(it, p)
            _list.Invalidate(it.Bounds)
        End If
        If Selected().FirstOrDefault() Is p Then ShowDetails()
    End Sub

    Private _detailsOf As InstalledProgram

    Private Sub ShowDetails()
        Dim p = Selected().FirstOrDefault()
        _dEmpty.Visible = p Is Nothing
        _dContent.Visible = p IsNot Nothing
        If p Is Nothing Then
            _detailsOf = Nothing
            Return
        End If
        _dName.Text = p.Name
        _dName.ForeColor = UiTheme.Accent
        _dPublisher.Text = If(p.Publisher <> "", p.Publisher, " ")
        Dim parts As New List(Of String)
        If p.SizeBytes > 0 Then parts.Add(Lang.Tr("Size: {0}", Fmt.Bytes(p.SizeBytes)) & If(p.SizeMeasured, " " & Lang.Tr("(measured)"), ""))
        If p.Version <> "" Then parts.Add(Lang.Tr("Version: {0}", p.Version))
        If p.InstallDate.HasValue Then parts.Add(Lang.Tr("Installed on: {0}", DateText(p.InstallDate)))
        If p.Kind = ProgramKind.Program Then parts.Add(Lang.Tr("Last used: {0}", If(p.LastUsed.HasValue, DateText(p.LastUsed), Lang.Tr("unknown"))))
        _dInfo.Text = String.Join("     ", parts)
        Dim cmd As String
        If p.Kind = ProgramKind.StoreApp Then
            cmd = "Remove-AppxPackage " & p.PackageFullName
        ElseIf p.HotfixId <> "" Then
            cmd = "wusa.exe /uninstall /kb:" & p.HotfixId.Substring(2)
        ElseIf p.UninstallString <> "" Then
            cmd = p.UninstallString
        Else
            cmd = Lang.Tr("No uninstaller registered: use Force uninstall.")
        End If
        _dCommand.Text = cmd
        ' the big icon only when the program changed (it is read from disk)
        If _detailsOf IsNot p Then
            _detailsOf = p
            Dim px As Integer = _bigIcon.Width
            Dim old = _bigIcon.Image
            _bigIcon.Image = If(ProgramIcons.Load(p, px), ProgramIcons.Placeholder(px))
            old?.Dispose()
        End If
    End Sub

    Private Async Sub UninstallSelected()
        Dim progs = Targets()
        If progs.Count = 0 Then Return
        Dim names As String = String.Join(Environment.NewLine, progs.Take(20).Select(Function(p) "• " & p.Name))
        If progs.Count > 20 Then names &= Environment.NewLine & Lang.Tr("... and {0} more", progs.Count - 20)
        If Not Confirm(Lang.Tr("Uninstall these programs? Each one's own uninstaller opens; follow it.") & Environment.NewLine & Environment.NewLine & names, True) Then Return
        Dim removed As New List(Of InstalledProgram)
        Dim stillThere As New List(Of String)
        Dim ok = Await RunAsync(Sub(ct)
                                    Dim n As Integer = 0
                                    For Each p In progs
                                        n += 1
                                        SetStatus(Lang.Tr("Uninstalling {0} ({1} of {2})...", p.Name, n, progs.Count))
                                        Try
                                            If UninstallCore.Uninstall(p, ct) Then removed.Add(p) Else stillThere.Add(p.Name)
                                        Catch ex As OperationCanceledException
                                            Throw
                                        Catch ex As Exception
                                            Log.Write("Uninstall of " & p.Name & " failed", ex)
                                            stillThere.Add(p.Name)
                                        End Try
                                    Next
                                End Sub, Lang.Tr("Uninstalling..."))
        For Each p In removed
            _all.Remove(p)
        Next
        UpdateCounts()
        Fill()
        If Not ok Then Return
        If stillThere.Count > 0 Then
            SetStatus(Lang.Tr("Still installed (the uninstaller was cancelled, failed or needs a restart): {0}. Force uninstall can remove a broken program.", String.Join(", ", stillThere)), UiTheme.Warn)
        Else
            SetStatus(Lang.Tr("{0} program(s) uninstalled.", removed.Count), UiTheme.Good)
        End If
        ' look for what each removed desktop program left behind
        For Each p In removed.Where(Function(x) x.Kind = ProgramKind.Program OrElse x.Kind = ProgramKind.Component)
            Await ShowLeftovers(p, True, False)
        Next
    End Sub

    Private Async Sub ForceUninstall()
        Dim p = Selected().FirstOrDefault()
        If p Is Nothing Then Return
        If Not Confirm(Lang.Tr("Force uninstall does not run the uninstaller of {0}: it finds the program's folders, its registry entries and its entry in this list, and you choose what to remove (folders go to the Recycle Bin, registry entries are backed up first). Use it when the normal uninstall fails or is missing. Continue?", p.Name), True) Then Return
        Await ShowLeftovers(p, False, True)
        If Not UninstallCore.StillInstalled(p) Then
            _all.Remove(p)
            UpdateCounts()
            Fill()
        End If
    End Sub

    Private Sub RemoveEntry()
        Dim p = Selected().FirstOrDefault()
        If p Is Nothing Then Return
        If Not Confirm(Lang.Tr("Remove {0} from the list of installed programs? Only its entry is removed (backed up as a .reg file first); its files stay. Use it for programs that are already gone.", p.Name)) Then Return
        Try
            UninstallCore.RemoveEntry(p)
            _all.Remove(p)
            UpdateCounts()
            Fill()
            SetStatus(Lang.Tr("The entry of {0} was removed.", p.Name), UiTheme.Good)
        Catch ex As Exception
            Log.Write("Could not remove the entry of " & p.Name, ex)
            SetStatus(ex.Message, UiTheme.Danger)
        End Try
    End Sub

    Private Async Sub LeftoversSelected()
        Dim p = Selected().FirstOrDefault()
        If p IsNot Nothing Then Await ShowLeftovers(p, False, False)
    End Sub

    Private Async Function ShowLeftovers(p As InstalledProgram, afterUninstall As Boolean, force As Boolean) As Task
        Dim found As New List(Of Leftover)
        Dim others = _all.Where(Function(o) o IsNot p).ToList()
        Dim ok = Await RunAsync(Sub(ct)
                                    found.AddRange(UninstallCore.FindLeftoverFolders(p, UninstallCore.LeftoverRoots(), others, force))
                                    found.AddRange(UninstallCore.FindLeftoverKeys(p))
                                End Sub, Lang.Tr("Looking for what {0} left behind...", p.Name))
        If Not ok Then Return
        If found.Count = 0 Then
            If afterUninstall Then
                SetStatus(Lang.Tr("{0} was removed cleanly; nothing was left behind.", p.Name), UiTheme.Good)
            Else
                SetStatus(Lang.Tr("No leftovers of {0} were found.", p.Name), UiTheme.Good)
            End If
            Return
        End If
        If Not afterUninstall AndAlso Not force AndAlso UninstallCore.StillInstalled(p) AndAlso
           Not Confirm(Lang.Tr("{0} is still installed, so these are its normal files. Show them anyway?", p.Name)) Then Return
        Using d As New LeftoversDialog(p, found)
            d.ShowDialog(FindForm())
            If d.Removed > 0 Then SetStatus(Lang.Tr("{0} leftover(s) of {1} removed.", d.Removed, p.Name), UiTheme.Good)
        End Using
    End Function
End Class

''' <summary>Lists what a program left behind; ticked items are removed (folders to the Recycle Bin, keys after a .reg backup).</summary>
Public Class LeftoversDialog
    Inherits Form

    Private ReadOnly _list As New DoubleBufferedListView With {.View = View.Details, .CheckBoxes = True, .FullRowSelect = True, .Dock = DockStyle.Fill}
    Public Property Removed As Integer

    Public Sub New(p As InstalledProgram, items As List(Of Leftover))
        Text = Lang.Tr("Leftovers of {0}", p.Name)
        Icon = UiTheme.AppIcon(32)
        Font = UiTheme.BodyFont
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(760, 420)
        MinimizeBox = False
        BackColor = UiTheme.Back
        Padding = New Padding(16)
        Dim info = UiTheme.MakeLabel(Lang.Tr("These have the program's name. Untick anything you want to keep."), True)
        info.Dock = DockStyle.Top
        info.Padding = New Padding(0, 0, 0, 8)
        _list.Columns.Add(Lang.Tr("Type"), 120)
        _list.Columns.Add(Lang.Tr("Location"), 500)
        _list.Columns.Add(Lang.Tr("Size"), 90, HorizontalAlignment.Right)
        For Each l In items
            Dim it As New ListViewItem(If(l.IsRegistry, Lang.Tr("Registry key"), Lang.Tr("Folder"))) With {.Tag = l, .Checked = l.Suggested}
            it.SubItems.Add(l.Path)
            it.SubItems.Add(If(l.IsRegistry, "", Fmt.Bytes(l.SizeBytes)))
            _list.Items.Add(it)
        Next
        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .FlowDirection = FlowDirection.RightToLeft, .AutoSize = True,
                                                 .Padding = New Padding(0, 10, 0, 0), .BackColor = Color.Transparent}
        Dim remove As New FlatButton(Lang.Tr("Remove ticked"), ButtonKind.Danger, ChrW(&HE74D))
        Dim close As New FlatButton(Lang.Tr("Keep all"), ButtonKind.Neutral) With {.Margin = New Padding(0, 0, 8, 0)}
        AddHandler remove.Click, Sub() RemoveTicked()
        AddHandler close.Click, Sub() Me.Close()
        buttons.Controls.Add(remove)
        buttons.Controls.Add(close)
        Dim frame As New BorderPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(1)}
        frame.Controls.Add(_list)
        Controls.Add(frame)
        Controls.Add(info)
        Controls.Add(buttons)
        UiTheme.Apply(Me)
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UiTheme.ApplyTitleBar(Me)
    End Sub

    Private Sub RemoveTicked()
        Dim errors As New List(Of String)
        For Each it In _list.CheckedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).ToList()
            Dim l = DirectCast(it.Tag, Leftover)
            Try
                If l.IsRegistry Then
                    UninstallCore.BackupAndDeleteKey(l.Path)
                Else
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(l.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
                    Log.Write("Leftover folder moved to the Recycle Bin: " & l.Path)
                End If
                _list.Items.Remove(it)
                Removed += 1
            Catch ex As Exception
                errors.Add(l.Path & ": " & ex.Message)
                Log.Write("Could not remove leftover " & l.Path, ex)
            End Try
        Next
        If errors.Count > 0 Then
            MessageBox.Show(Me, String.Join(Environment.NewLine, errors), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Else
            Close()
        End If
    End Sub
    Protected Overrides Sub OnLoad(e As EventArgs)
        DialogLayout.ScaleForDpi(Me)
        MyBase.OnLoad(e)
    End Sub
End Class
