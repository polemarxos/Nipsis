Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Duplicate Files Finder: files with exactly the same content, in the folders you choose.</summary>
Public Class DuplicatesPage
    Inherits ToolPage

    Private ReadOnly _folders As New ListBox With {.Dock = DockStyle.Fill, .IntegralHeight = False, .BorderStyle = BorderStyle.None}
    Private ReadOnly _list As ListView
    Private ReadOnly _minSize As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 110, .Margin = New Padding(4, 4, 12, 0)}
    Private ReadOnly _delete As FlatButton
    Private ReadOnly _scan As FlatButton
    Private ReadOnly MinSizes As Integer() = {0, 1, 100, 1024, 10 * 1024, 100 * 1024}

    Public Sub New()
        MyBase.New(Lang.Tr("Duplicate Files Finder"), Lang.Tr("Finds files with exactly the same content (checked byte by byte with SHA-256, not by name). The oldest copy in each group stays unticked; ticked copies go to the Recycle Bin."), ChrW(&HE8C8))
        AddButton(Lang.Tr("Add folder"), ButtonKind.Neutral, ChrW(&HE710), AddressOf AddFolder)
        AddButton(Lang.Tr("Remove folder"), ButtonKind.Neutral, ChrW(&HE711), Sub()
                                                                              If _folders.SelectedIndex >= 0 Then _folders.Items.RemoveAt(_folders.SelectedIndex)
                                                                              _scan.Enabled = _folders.Items.Count > 0
                                                                          End Sub)
        Dim lbl = UiTheme.MakeLabel(Lang.Tr("Smallest file:"))
        lbl.Margin = New Padding(10, 9, 0, 0)
        Toolbar.Controls.Add(lbl)
        Toolbar.Controls.Add(_minSize)
        For Each kb In MinSizes
            _minSize.Items.Add(If(kb = 0, Lang.Tr("Any size"), Fmt.Bytes(kb * 1024L)))
        Next
        Dim cur As Integer = Array.IndexOf(MinSizes, AppSettings.Current.DuplicateMinKB)
        _minSize.SelectedIndex = If(cur >= 0, cur, 1)
        AddHandler _minSize.SelectedIndexChanged, Sub()
                                                      AppSettings.Current.DuplicateMinKB = MinSizes(_minSize.SelectedIndex)
                                                      AppSettings.Current.Save()
                                                  End Sub
        _scan = AddButton(Lang.Tr("Find duplicates"), ButtonKind.Primary, ChrW(&HE721), AddressOf Scan)
        _delete = AddButton(Lang.Tr("Remove ticked"), ButtonKind.Danger, ChrW(&HE74D), AddressOf RemoveTicked)
        _delete.Enabled = False
        ' "Select all" ticks every copy except the oldest of each group, so one copy always stays
        AddSelectButtons(Function() _list, AddressOf TickAllButOldest)
        DisableWhileBusy(_minSize, _folders)

        _list = MakeList("File|280", "Size|100|r", "Modified|140", "Folder|440")
        _list.CheckBoxes = True
        AddHandler _list.ItemChecked, Sub() UpdateDeleteButton()
        AddHandler _list.DoubleClick, Sub()
                                          If _list.SelectedItems.Count > 0 Then OpenInExplorer(DirectCast(_list.SelectedItems(0).Tag, FileEntry).FullPath)
                                      End Sub

        Dim top As New Panel With {.Dock = DockStyle.Top, .Height = 92, .Padding = New Padding(0, 0, 0, 10), .BackColor = Color.Transparent}
        top.Controls.Add(Framed(_folders))
        Body.Controls.Add(Framed(_list))
        Body.Controls.Add(top)
        FileDrop.Enable(_folders, Sub(paths)
                                      For Each p In paths.Where(Function(x) Directory.Exists(x))
                                          AddFolderPath(p)
                                      Next
                                  End Sub)
        AddFolderPath(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures))
        AddFolderPath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
        AddFolderPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))
        SetStatus(Lang.Tr("Choose the folders to search (or drag them onto the folder list) and press Find duplicates."))
    End Sub

    Private Sub AddFolderPath(p As String)
        If String.IsNullOrEmpty(p) OrElse Not Directory.Exists(p) Then Return
        For Each x As String In _folders.Items
            If x.Equals(p, StringComparison.OrdinalIgnoreCase) Then Return
        Next
        _folders.Items.Add(p)
        _scan.Enabled = True
    End Sub

    Private Sub AddFolder()
        Using d As New FolderBrowserDialog With {.Description = Lang.Tr("Folder to search"), .UseDescriptionForTitle = True}
            If d.ShowDialog(FindForm()) = DialogResult.OK Then AddFolderPath(d.SelectedPath)
        End Using
    End Sub

    Private _filling As Boolean

    Protected Overrides Sub OnBulkCheckStart()
        _filling = True
    End Sub

    Protected Overrides Sub OnBulkCheckEnd()
        _filling = False
        UpdateDeleteButton()
    End Sub

    Private Sub TickAllButOldest()
        OnBulkCheckStart()
        _list.BeginUpdate()
        For Each g As ListViewGroup In _list.Groups
            ' the oldest copy by date (not by row: the list may have been sorted by another column)
            Dim rows = g.Items.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing AndAlso TypeOf i.Tag Is FileEntry).ToList()
            Dim oldest = rows.OrderBy(Function(i) DirectCast(i.Tag, FileEntry).Modified).FirstOrDefault()
            For Each it In rows
                it.Checked = it IsNot oldest
            Next
        Next
        _list.EndUpdate()
        OnBulkCheckEnd()
    End Sub

    Private Sub UpdateDeleteButton()
        If _filling Then Return            ' filling thousands of ticked rows would recount the list for every row
        Dim n As Integer = _list.CheckedItems.Count
        _delete.Enabled = n > 0 AndAlso Not IsBusy
        If n > 0 Then
            Dim total As Long = _list.CheckedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing AndAlso TypeOf i.Tag Is FileEntry).Sum(Function(i) DirectCast(i.Tag, FileEntry).Size)
            SetStatus(Lang.Tr("{0} copies ticked ({1}).", n, Fmt.Bytes(total)), UiTheme.Accent)
        End If
    End Sub

    Private Async Sub Scan()
        Dim folders = _folders.Items.Cast(Of String)().ToList()
        If folders.Count = 0 Then Return
        Dim minBytes As Long = MinSizes(Math.Max(0, _minSize.SelectedIndex)) * 1024L
        Dim groups As List(Of DuplicateGroup) = Nothing
        Dim ok = Await RunAsync(Sub(ct)
                                    groups = DuplicateCore.Find(folders, minBytes, Sub(p, pc)
                                                                                      If pc > 0 Then
                                                                                          SetProgress(pc)
                                                                                          SetStatus(Lang.Tr("Comparing... {0} %", pc))
                                                                                      Else
                                                                                          SetStatus(Lang.Tr("Listing files... {0}", p))
                                                                                      End If
                                                                                  End Sub, ct)
                                End Sub, Lang.Tr("Listing files..."))
        If Not ok Then Return
        _filling = True
        _list.BeginUpdate()
        _list.Items.Clear()
        _list.Groups.Clear()
        Dim n As Integer = 0
        For Each g In groups.Take(2000)
            n += 1
            Dim lg As New ListViewGroup(Lang.Tr("Group {0}: {1} copies of {2}", n, g.Files.Count, Fmt.Bytes(g.Size)))
            _list.Groups.Add(lg)
            Dim first As Boolean = True
            For Each f In g.Files
                Dim it As New ListViewItem(Path.GetFileName(f.FullPath), lg) With {.Tag = f, .Checked = Not first}
                it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = Fmt.Bytes(f.Size), .Tag = CLng(f.Size)})
                it.SubItems.Add(f.Modified.ToString("g"))
                it.SubItems.Add(Path.GetDirectoryName(f.FullPath))
                If first Then it.ForeColor = UiTheme.Good
                _list.Items.Add(it)
                first = False
            Next
        Next
        _list.EndUpdate()
        _filling = False
        If groups.Count = 0 Then
            SetStatus(Lang.Tr("No duplicate files found."), UiTheme.Good)
        Else
            SetStatus(Lang.Tr("{0} group(s) of duplicates; {1} can be freed.", groups.Count, Fmt.Bytes(groups.Sum(Function(g) g.Wasted))), UiTheme.Accent)
        End If
        _delete.Enabled = _list.CheckedItems.Count > 0
    End Sub

    Private Sub RemoveTicked()
        Dim items = _list.CheckedItems.Cast(Of ListViewItem)().ToList()
        If items.Count = 0 Then Return
        ' never every copy of a group
        For Each g As ListViewGroup In _list.Groups
            If g.Items.Count > 0 AndAlso g.Items.Cast(Of ListViewItem)().All(Function(i) i.Checked) Then
                MessageBox.Show(FindForm(), Lang.Tr("In ""{0}"" every copy is ticked. Leave at least one copy unticked.", g.Header), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
        Next
        Dim total As Long = items.Sum(Function(i) DirectCast(i.Tag, FileEntry).Size)
        If Not Confirm(Lang.Tr("Move {0} copies ({1}) to the Recycle Bin?", items.Count, Fmt.Bytes(total))) Then Return
        Dim removed As Integer = 0
        For Each it In items
            Dim f = DirectCast(it.Tag, FileEntry)
            Try
                Recycle(f.FullPath)
                _list.Items.Remove(it)
                removed += 1
            Catch ex As Exception
                it.ForeColor = UiTheme.Danger
                Log.Write("Could not remove " & f.FullPath, ex)
            End Try
        Next
        Log.Write("Duplicate finder moved " & removed & " file(s) to the Recycle Bin")
        For Each g In _list.Groups.Cast(Of ListViewGroup)().ToList()
            If g.Items.Count < 2 Then
                For Each it In g.Items.Cast(Of ListViewItem)().ToList()
                    _list.Items.Remove(it)
                Next
                _list.Groups.Remove(g)
            End If
        Next
        _delete.Enabled = _list.CheckedItems.Count > 0
        SetStatus(Lang.Tr("{0} copies moved to the Recycle Bin.", removed), UiTheme.Good)
    End Sub
End Class
