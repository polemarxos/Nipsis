Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Uninstall Manager: installed programs, their own uninstaller, then a search for what they left behind.</summary>
Public Class UninstallPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _search As New TextBox With {.Width = 220, .Margin = New Padding(0, 6, 8, 0)}
    Private ReadOnly _hideSystem As New CheckBox With {.AutoSize = True, .Margin = New Padding(6, 8, 8, 0)}
    Private ReadOnly _uninstall As FlatButton
    Private ReadOnly _leftovers As FlatButton
    Private _all As New List(Of InstalledProgram)
    Private _loaded As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Uninstall Manager"), Lang.Tr("Removes programs with their own uninstaller, then finds the folders and registry entries they left behind. Folders go to the Recycle Bin and registry entries are backed up first."), ChrW(&HE74D))
        _uninstall = AddButton(Lang.Tr("Uninstall"), ButtonKind.Danger, ChrW(&HE74D), AddressOf UninstallSelected)
        _leftovers = AddButton(Lang.Tr("Find leftovers"), ButtonKind.Neutral, ChrW(&HE721), AddressOf LeftoversSelected)
        AddButton(Lang.Tr("Open location"), ButtonKind.Neutral, ChrW(&HE838), Sub()
                                                                               Dim p = Selected().FirstOrDefault()
                                                                               If p IsNot Nothing AndAlso p.InstallLocation <> "" Then OpenInExplorer(p.InstallLocation)
                                                                           End Sub)
        AddButton(Lang.Tr("Refresh"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf LoadList)
        AddSelectButtons(Function() _list)
        Dim lbl = UiTheme.MakeLabel(Lang.Tr("Search:"))
        lbl.Margin = New Padding(6, 9, 4, 0)
        Toolbar.Controls.Add(lbl)
        Toolbar.Controls.Add(_search)
        _hideSystem.Text = Lang.Tr("Hide updates and system components")
        _hideSystem.Checked = AppSettings.Current.UninstallHideSystem
        Toolbar.Controls.Add(_hideSystem)
        AddHandler _search.TextChanged, Sub() Fill()
        AddHandler _hideSystem.CheckedChanged, Sub()
                                                   AppSettings.Current.UninstallHideSystem = _hideSystem.Checked
                                                   AppSettings.Current.Save()
                                                   Fill()
                                               End Sub
        DisableWhileBusy(_search, _hideSystem)
        _list = MakeList("Program|300", "Publisher|200", "Version|120", "Size|90|r", "Installed|100|r")
        _list.MultiSelect = True
        AddHandler _list.SelectedIndexChanged, Sub() UpdateButtons()
        AddHandler _list.DoubleClick, Sub() UninstallSelected()
        Body.Controls.Add(Framed(_list))
        UpdateButtons()
    End Sub

    Public Overrides Sub OnShown()
        If Not _loaded Then LoadList()
    End Sub

    Private Function Selected() As List(Of InstalledProgram)
        Return _list.SelectedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).Select(Function(i) DirectCast(i.Tag, InstalledProgram)).ToList()
    End Function

    Private Sub UpdateButtons()
        If IsBusy Then Return
        Dim n As Integer = Selected().Count
        _uninstall.Enabled = n > 0
        _leftovers.Enabled = n = 1
    End Sub

    Private Async Sub LoadList()
        _loaded = True
        Dim all As List(Of InstalledProgram) = Nothing
        If Not Await RunAsync(Sub(ct) all = UninstallCore.LoadAll(), Lang.Tr("Reading installed programs...")) Then Return
        _all = all
        Fill()
    End Sub

    Private Sub Fill()
        Dim q As String = _search.Text.Trim()
        Dim shown = _all.Where(Function(p) Not (_hideSystem.Checked AndAlso p.IsSystem)).
                         Where(Function(p) q = "" OrElse p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) OrElse
                                                         p.Publisher.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList()
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each p In shown
            Dim it As New ListViewItem(p.Name) With {.Tag = p}
            it.SubItems.Add(p.Publisher)
            it.SubItems.Add(p.Version)
            it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = If(p.SizeBytes > 0, Fmt.Bytes(p.SizeBytes), ""), .Tag = p.SizeBytes})
            it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = If(p.InstallDate.HasValue, p.InstallDate.Value.ToShortDateString(), ""),
                                                                    .Tag = If(p.InstallDate, Date.MinValue)})
            If p.IsSystem Then it.ForeColor = UiTheme.SubText
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        SetStatus(Lang.Tr("{0} programs shown.", shown.Count))
        UpdateButtons()
    End Sub

    Private Async Sub UninstallSelected()
        Dim progs = Selected()
        If progs.Count = 0 Then Return
        Dim names As String = String.Join(Environment.NewLine, progs.Select(Function(p) "• " & p.Name))
        If Not Confirm(Lang.Tr("Uninstall these programs? Each one's own uninstaller opens; follow it.") & Environment.NewLine & Environment.NewLine & names, True) Then Return
        Dim removed As New List(Of InstalledProgram)
        Dim stillThere As New List(Of String)
        Dim ok = Await RunAsync(Sub(ct)
                                    Dim n As Integer = 0
                                    For Each p In progs
                                        n += 1
                                        SetStatus(Lang.Tr("Uninstalling {0} ({1} of {2})...", p.Name, n, progs.Count))
                                        If UninstallCore.Uninstall(p, ct) Then removed.Add(p) Else stillThere.Add(p.Name)
                                    Next
                                End Sub, Lang.Tr("Uninstalling..."))
        For Each p In removed
            _all.Remove(p)
        Next
        Fill()
        If Not ok Then Return
        If stillThere.Count > 0 Then
            SetStatus(Lang.Tr("Still installed (the uninstaller was cancelled or needs a restart): {0}", String.Join(", ", stillThere)), UiTheme.Warn)
        Else
            SetStatus(Lang.Tr("{0} program(s) uninstalled.", removed.Count), UiTheme.Good)
        End If
        ' look for what each removed program left behind
        For Each p In removed
            Await ShowLeftovers(p, True)
        Next
    End Sub

    Private Async Sub LeftoversSelected()
        Dim p = Selected().FirstOrDefault()
        If p IsNot Nothing Then Await ShowLeftovers(p, False)
    End Sub

    Private Async Function ShowLeftovers(p As InstalledProgram, afterUninstall As Boolean) As Threading.Tasks.Task
        Dim found As New List(Of Leftover)
        Dim others = _all.Where(Function(o) o IsNot p).ToList()
        Dim ok = Await RunAsync(Sub(ct)
                                    found.AddRange(UninstallCore.FindLeftoverFolders(p, UninstallCore.LeftoverRoots(), others))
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
        If Not afterUninstall AndAlso UninstallCore.StillInstalled(p) AndAlso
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
            Dim it As New ListViewItem(If(l.IsRegistry, Lang.Tr("Registry key"), Lang.Tr("Folder"))) With {.Tag = l, .Checked = True}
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
