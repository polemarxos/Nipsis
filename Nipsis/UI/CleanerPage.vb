Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Disk Cleaner: temporary files, caches, error reports and the Recycle Bin.</summary>
Public Class CleanerPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _targets As New List(Of CleanTarget)
    Private ReadOnly _scans As New Dictionary(Of String, CleanScanResult)
    Private ReadOnly _clean As FlatButton
    Private ReadOnly _remove As FlatButton
    Private _filling As Boolean
    Private ReadOnly GroupOrder As String() = {"Windows", "Programs", "Developer tools", "Browsers", "Your folders and files"}

    Public Sub New()
        MyBase.New(Lang.Tr("Disk Cleaner"), Lang.Tr("Frees space by removing temporary files, caches and old reports. Your documents, passwords and browser history are never touched."), ChrW(&HE74D))
        AddButton(Lang.Tr("Analyze"), ButtonKind.Neutral, ChrW(&HE721), AddressOf Analyze)
        _clean = AddButton(Lang.Tr("Clean"), ButtonKind.Primary, ChrW(&HE74D), AddressOf Clean)
        _clean.Enabled = False
        AddButton(Lang.Tr("Add folder"), ButtonKind.Neutral, ChrW(&HE8B7), AddressOf AddFolder)
        AddButton(Lang.Tr("Add file"), ButtonKind.Neutral, ChrW(&HE710), AddressOf AddFile)
        _remove = AddButton(Lang.Tr("Remove from list"), ButtonKind.Neutral, ChrW(&HE711), AddressOf RemoveCustom)
        _remove.Enabled = False
        AddSelectButtons(Function() _list)

        _list = MakeList("Item|300", "Size|110|r", "Details|520")
        _list.CheckBoxes = True
        _list.ShowItemToolTips = True
        AddHandler _list.ItemChecked, AddressOf OnChecked
        AddHandler _list.SelectedIndexChanged, Sub() _remove.Enabled = SelectedCustom().Count > 0 AndAlso Not IsBusy
        Body.Controls.Add(Framed(_list))
        FileDrop.Enable(_list, AddressOf AddPaths)
        FillList()
        SetStatus(Lang.Tr("Press Analyze to see how much space can be freed."))
    End Sub

    ''' <summary>Builds the list: the built-in items, then the folders and files the user added.</summary>
    Private Sub FillList()
        _targets.Clear()
        _targets.AddRange(CleanerCore.DefaultTargets())
        For Each p In AppSettings.Current.CustomCleanPaths
            _targets.Add(CleanerCore.CustomTarget(p))
        Next
        _filling = True
        _list.BeginUpdate()
        _list.Items.Clear()
        _list.Groups.Clear()
        Dim groups As New Dictionary(Of String, ListViewGroup)
        For Each g In GroupOrder
            If Not _targets.Any(Function(t) t.Group = g) Then Continue For
            Dim lg As New ListViewGroup(g, Lang.Tr(g))
            _list.Groups.Add(lg)
            groups(g) = lg
        Next
        Dim s = AppSettings.Current
        For Each t In _targets
            Dim it As New ListViewItem(Lang.Tr(t.Name), groups(t.Group)) With {.Tag = t, .ToolTipText = Lang.Tr(t.Description)}
            Dim r As CleanScanResult = Nothing
            If _scans.TryGetValue(t.Id, r) Then
                it.SubItems.Add(If(r.SkipReason <> "", "-", Fmt.Bytes(r.Bytes)))
                it.SubItems.Add(If(r.SkipReason <> "", r.SkipReason, Lang.Tr("{0} files", Fmt.Number(r.Files.Count))))
            Else
                it.SubItems.Add("")
                it.SubItems.Add(Lang.Tr(t.Description))
            End If
            it.Checked = If(s.CleanerUnchecked.Contains(t.Id), False, If(s.CleanerUnchecked.Contains("+" & t.Id), True, t.CheckedByDefault))
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        _filling = False
        UpdateTotal()
    End Sub

    Private Function SelectedCustom() As List(Of CleanTarget)
        Return _list.SelectedItems.Cast(Of ListViewItem)().Select(Function(i) DirectCast(i.Tag, CleanTarget)).Where(Function(t) t.IsCustom).ToList()
    End Function

    Private Sub AddFolder()
        Using d As New FolderBrowserDialog With {.Description = Lang.Tr("Folder to clean (everything inside it is deleted)"), .UseDescriptionForTitle = True}
            If d.ShowDialog(FindForm()) = DialogResult.OK Then AddPaths(New List(Of String) From {d.SelectedPath})
        End Using
    End Sub

    Private Sub AddFile()
        Using d As New OpenFileDialog With {.Multiselect = True, .Title = Lang.Tr("Files to clean")}
            If d.ShowDialog(FindForm()) = DialogResult.OK Then AddPaths(d.FileNames.ToList())
        End Using
    End Sub

    ''' <summary>Adds folders/files the user chose (also by dragging them onto the list). System folders are refused.</summary>
    Private Sub AddPaths(paths As List(Of String))
        Dim s = AppSettings.Current
        Dim added As Integer = 0
        For Each p In paths
            If Not IO.File.Exists(p) AndAlso Not IO.Directory.Exists(p) Then Continue For
            Dim full As String = IO.Path.TrimEndingDirectorySeparator(IO.Path.GetFullPath(p))
            If s.CustomCleanPaths.Any(Function(x) x.Equals(full, StringComparison.OrdinalIgnoreCase)) Then Continue For
            If CleanerCore.IsProtectedPath(full) Then
                MessageBox.Show(FindForm(), Lang.Tr("{0} is a system or personal main folder, so it cannot be emptied by the cleaner.", full), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Continue For
            End If
            s.CustomCleanPaths.Add(full)
            added += 1
        Next
        If added = 0 Then Return
        s.Save()
        FillList()
        SetStatus(Lang.Tr("Added. Press Analyze to see their size."), UiTheme.Accent)
    End Sub

    Private Sub RemoveCustom()
        Dim sel = SelectedCustom()
        If sel.Count = 0 Then Return
        Dim s = AppSettings.Current
        For Each t In sel
            s.CustomCleanPaths.RemoveAll(Function(x) x.Equals(t.Name, StringComparison.OrdinalIgnoreCase))
            s.CleanerUnchecked.Remove(t.Id)
            s.CleanerUnchecked.Remove("+" & t.Id)
            _scans.Remove(t.Id)
        Next
        s.Save()
        FillList()
        _remove.Enabled = False
    End Sub

    ''' <summary>
    ''' Remembers whether an item is ticked (only when it differs from its default). Only the item that changed is
    ''' looked at: while Windows builds the list it reports each tick before all rows exist, so going through the
    ''' whole list here could meet rows that are not there yet.
    ''' </summary>
    Private _bulk As Boolean

    Protected Overrides Sub OnBulkCheckStart()
        _bulk = True
    End Sub

    ''' <summary>After Select all/none: save all ticks once (not once per row) and update the total.</summary>
    Protected Overrides Sub OnBulkCheckEnd()
        _bulk = False
        Dim s = AppSettings.Current
        For Each it In Rows()
            Dim t = DirectCast(it.Tag, CleanTarget)
            s.CleanerUnchecked.Remove(t.Id)
            s.CleanerUnchecked.Remove("+" & t.Id)
            If it.Checked <> t.CheckedByDefault Then s.CleanerUnchecked.Add(If(it.Checked, "+" & t.Id, t.Id))
        Next
        s.Save()
        UpdateTotal()
    End Sub

    Private Sub OnChecked(sender As Object, e As ItemCheckedEventArgs)
        If _filling OrElse _bulk Then Return
        Dim t = TryCast(e.Item?.Tag, CleanTarget)
        If t Is Nothing Then Return
        Dim s = AppSettings.Current
        s.CleanerUnchecked.Remove(t.Id)
        s.CleanerUnchecked.Remove("+" & t.Id)
        If e.Item.Checked <> t.CheckedByDefault Then s.CleanerUnchecked.Add(If(e.Item.Checked, "+" & t.Id, t.Id))
        s.Save()                ' writes only when something really changed
        UpdateTotal()
    End Sub

    ''' <summary>The rows of the list that exist and belong to a cleaner item.</summary>
    Private Function Rows() As List(Of ListViewItem)
        Dim l As New List(Of ListViewItem)
        For i As Integer = 0 To _list.Items.Count - 1
            Dim it As ListViewItem = Nothing
            Try
                it = _list.Items(i)
            Catch
            End Try
            If it IsNot Nothing AndAlso TypeOf it.Tag Is CleanTarget Then l.Add(it)
        Next
        Return l
    End Function

    Private Sub UpdateTotal()
        If _scans.Count = 0 Then Return
        ' a file found by two items (e.g. a folder you added inside Temp) is counted once
        Dim total As Long = 0
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each it In Rows()
            Dim r As CleanScanResult = Nothing
            If Not it.Checked OrElse Not _scans.TryGetValue(DirectCast(it.Tag, CleanTarget).Id, r) Then Continue For
            If r.Target.IsRecycleBin Then
                total += r.Bytes
                Continue For
            End If
            For i As Integer = 0 To r.Files.Count - 1
                If seen.Add(r.Files(i)) Then total += r.Sizes(i)
            Next
        Next
        _clean.Enabled = total > 0
        SetStatus(Lang.Tr("{0} can be freed from the ticked items.", Fmt.Bytes(total)), UiTheme.Accent)
    End Sub

    Private Async Sub Analyze()
        _scans.Clear()
        Dim checkedTargets = Rows().Select(Function(i) DirectCast(i.Tag, CleanTarget)).ToList()
        Dim ok = Await RunAsync(Sub(ct)
                                    For Each t In checkedTargets
                                        SetStatus(Lang.Tr("Checking {0}...", Lang.Tr(t.Name)))
                                        Dim r = CleanerCore.Scan(t, ct)
                                        SyncLock _scans
                                            _scans(t.Id) = r
                                        End SyncLock
                                    Next
                                End Sub, Lang.Tr("Analyzing..."))
        For Each it In Rows()
            Dim t = DirectCast(it.Tag, CleanTarget)
            Dim r As CleanScanResult = Nothing
            If _scans.TryGetValue(t.Id, r) Then
                If r.SkipReason <> "" Then
                    it.SubItems(1).Text = "-"
                    it.SubItems(2).Text = r.SkipReason
                    it.ForeColor = UiTheme.Warn
                Else
                    it.SubItems(1).Text = Fmt.Bytes(r.Bytes)
                    it.SubItems(1).Tag = r.Bytes
                    it.SubItems(2).Text = If(t.IsRecycleBin, Lang.Tr(t.Description), Lang.Tr("{0} files", Fmt.Number(r.Files.Count)))
                    it.ForeColor = If(r.Bytes > 0, UiTheme.Text, UiTheme.SubText)
                End If
            End If
        Next
        If ok Then UpdateTotal()
    End Sub

    Private Async Sub Clean()
        Dim chosen As New List(Of CleanScanResult)
        For Each it In Rows()
            Dim r As CleanScanResult = Nothing
            If it.Checked AndAlso _scans.TryGetValue(DirectCast(it.Tag, CleanTarget).Id, r) AndAlso r.Bytes > 0 Then chosen.Add(r)
        Next
        If chosen.Count = 0 Then Return
        Dim total As Long = chosen.Sum(Function(r) r.Bytes)
        Dim msg As String = Lang.Tr("Delete {0} of temporary files from {1} item(s)?", Fmt.Bytes(total), chosen.Count)
        Dim own = chosen.Where(Function(r) r.Target.IsCustom).Select(Function(r) r.Target.Name).ToList()
        If own.Count > 0 Then msg &= Environment.NewLine & Environment.NewLine & Lang.Tr("These folders and files of yours are emptied for good:") & Environment.NewLine & String.Join(Environment.NewLine, own)
        If Not Confirm(msg, own.Count > 0) Then Return
        Dim freed As Long = 0, failed As Integer = 0
        Dim ok = Await RunAsync(Sub(ct)
                                    For Each r In chosen
                                        SetStatus(Lang.Tr("Cleaning {0}...", Lang.Tr(r.Target.Name)))
                                        Dim res = CleanerCore.Clean(r, ct)
                                        freed += res.FreedBytes
                                        failed += res.Failed
                                    Next
                                End Sub, Lang.Tr("Cleaning..."))
        Log.Write("Disk Cleaner freed " & freed & " bytes (" & failed & " files in use)")
        _scans.Clear()
        _clean.Enabled = False
        For Each it In Rows()
            it.SubItems(1).Text = ""
            it.SubItems(2).Text = Lang.Tr(DirectCast(it.Tag, CleanTarget).Description)
            it.ForeColor = UiTheme.Text
        Next
        If ok Then
            Dim doneMsg As String = Lang.Tr("Done: {0} freed.", Fmt.Bytes(freed))
            If failed > 0 Then doneMsg &= " " & Lang.Tr("{0} files were in use and were left alone.", failed)
            SetStatus(doneMsg, UiTheme.Good)
        End If
    End Sub
End Class
