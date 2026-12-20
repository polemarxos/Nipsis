Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Duplicate Files Finder: files with exactly the same content, in the folders you choose.</summary>
Public Class DuplicatesPage
    Inherits ToolPage

    Private ReadOnly _folders As New ListBox With {.Dock = DockStyle.Fill, .IntegralHeight = False, .BorderStyle = BorderStyle.None}
    Private ReadOnly _list As ListView
    Private ReadOnly _delete As FlatButton
    Private ReadOnly _scan As FlatButton
    Private _byContent As Boolean = True
    Private _similar As Boolean
    Private ReadOnly _preview As New PictureBox With {.Dock = DockStyle.Fill, .SizeMode = PictureBoxSizeMode.Zoom, .BackColor = Color.Transparent}
    Private ReadOnly _previewInfo As Label
    Private ReadOnly _previewPane As Panel

    Public Sub New()
        MyBase.New(Lang.Tr("Duplicate Files Finder"), Lang.Tr("Finds files with exactly the same content (checked with SHA-256); Options can also match by name, size or date. The oldest copy in each group stays unticked; ticked copies go to the Recycle Bin."), ChrW(&HE8C8))
        AddButton(Lang.Tr("Add folder"), ButtonKind.Neutral, ChrW(&HE710), AddressOf AddFolder)
        Dim drive As FlatButton = Nothing
        drive = AddButton(Lang.Tr("Add drive"), ButtonKind.Neutral, ChrW(&HEDA2), Sub() ShowDrives(drive))
        AddButton(Lang.Tr("Remove folder"), ButtonKind.Neutral, ChrW(&HE711), Sub()
                                                                              If _folders.SelectedIndex >= 0 Then _folders.Items.RemoveAt(_folders.SelectedIndex)
                                                                              _scan.Enabled = _folders.Items.Count > 0
                                                                              SaveFolders()
                                                                          End Sub)
        AddButton(Lang.Tr("Options"), ButtonKind.Neutral, ChrW(&HE713), AddressOf ShowOptions)
        _scan = AddButton(Lang.Tr("Find duplicates"), ButtonKind.Primary, ChrW(&HE721), AddressOf Scan)
        _delete = AddButton(Lang.Tr("Remove ticked"), ButtonKind.Danger, ChrW(&HE74D), AddressOf RemoveTicked)
        _delete.Enabled = False
        ' "Select all" ticks every copy except the oldest of each group, so one copy always stays
        AddSelectButtons(Function() _list, AddressOf TickAllButOldest)
        DisableWhileBusy(_folders)

        _list = MakeList("File|280", "Size|100|r", "Modified|140", "Folder|440")
        _list.CheckBoxes = True
        AddHandler _list.ItemChecked, Sub() UpdateDeleteButton()
        AddHandler _list.DoubleClick, Sub()
                                          If _list.SelectedItems.Count > 0 Then OpenInExplorer(DirectCast(_list.SelectedItems(0).Tag, FileEntry).FullPath)
                                      End Sub

        ' a preview of the selected picture, to see that "similar" pictures really are the same
        _previewInfo = UiTheme.MakeLabel("", True)
        _previewInfo.AutoSize = False
        _previewInfo.Dock = DockStyle.Bottom
        _previewInfo.Height = 40
        _previewInfo.TextAlign = ContentAlignment.MiddleCenter
        Dim previewInner As New Panel With {.Dock = DockStyle.Fill, .Padding = New Padding(8), .BackColor = Color.Transparent}
        previewInner.Controls.Add(_preview)
        previewInner.Controls.Add(_previewInfo)
        _previewPane = New Panel With {.Dock = DockStyle.Right, .Width = 320, .Padding = New Padding(10, 0, 0, 0), .BackColor = Color.Transparent, .Visible = False}
        _previewPane.Controls.Add(Framed(previewInner))
        AddHandler _list.SelectedIndexChanged, Sub() ShowPreview()

        Dim top As New Panel With {.Dock = DockStyle.Top, .Height = 92, .Padding = New Padding(0, 0, 0, 10), .BackColor = Color.Transparent}
        top.Controls.Add(Framed(_folders))
        Body.Controls.Add(Framed(_list))
        Body.Controls.Add(_previewPane)
        Body.Controls.Add(top)
        FileDrop.Enable(_folders, Sub(paths)
                                      For Each p In paths.Where(Function(x) Directory.Exists(x))
                                          AddFolderPath(p)
                                      Next
                                  End Sub)
        _loading = True
        Dim saved = AppSettings.Current.DuplicateFolders
        If saved Is Nothing Then
            AddFolderPath(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures))
            AddFolderPath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))
            AddFolderPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))
        Else
            For Each p In saved
                AddFolderPath(p)
            Next
        End If
        _loading = False
        _scan.Enabled = _folders.Items.Count > 0
        SetStatus(Lang.Tr("Choose the folders to search (or drag them onto the folder list) and press Find duplicates.") & "  " & OptionsSummary())
    End Sub

    Private _loading As Boolean

    Private Sub AddFolderPath(p As String)
        If String.IsNullOrEmpty(p) OrElse Not Directory.Exists(p) Then Return
        For Each x As String In _folders.Items
            If x.Equals(p, StringComparison.OrdinalIgnoreCase) Then Return
        Next
        _folders.Items.Add(p)
        _scan.Enabled = True
        SaveFolders()
    End Sub

    ''' <summary>The folder list is kept for next time.</summary>
    Private Sub SaveFolders()
        If _loading Then Return
        AppSettings.Current.DuplicateFolders = _folders.Items.Cast(Of String)().ToList()
        AppSettings.Current.Save()
    End Sub

    ''' <summary>A menu of the drives (fixed and removable) to add a whole drive.</summary>
    Private Sub ShowDrives(anchor As Control)
        Dim m As New ContextMenuStrip With {.Font = UiTheme.BodyFont}
        UiTheme.StyleMenu(m)
        For Each d In DriveInfo.GetDrives()
            Try
                If Not d.IsReady OrElse (d.DriveType <> DriveType.Fixed AndAlso d.DriveType <> DriveType.Removable) Then Continue For
                Dim label As String = If(d.VolumeLabel <> "", d.VolumeLabel, Lang.Tr("Local disk"))
                Dim root As String = d.RootDirectory.FullName
                m.Items.Add(String.Format("{0}  {1}   ({2} / {3})", root.TrimEnd("\"c), label, Fmt.Bytes(d.TotalSize - d.AvailableFreeSpace), Fmt.Bytes(d.TotalSize)),
                            Nothing, Sub() AddFolderPath(root))
            Catch
            End Try
        Next
        If m.Items.Count = 0 Then Return
        AddHandler m.Closed, Sub() BeginInvoke(Sub() m.Dispose())
        m.Show(anchor, New Point(0, anchor.Height))
    End Sub


    Private Sub ShowOptions()
        Using d As New DuplicateOptionsDialog()
            If d.ShowDialog(FindForm()) = DialogResult.OK Then SetStatus(OptionsSummary(), UiTheme.Accent)
        End Using
    End Sub

    ''' <summary>"Compares: content · files from 1 KB · all files · 2 folders skipped"</summary>
    Private Shared Function OptionsSummary() As String
        Dim s = AppSettings.Current
        Dim what As New List(Of String)
        If s.DuplicateSameContent Then what.Add(Lang.Tr("content"))
        If s.DuplicateSameName Then what.Add(Lang.Tr("name"))
        If s.DuplicateSameSize AndAlso Not s.DuplicateSameContent Then what.Add(Lang.Tr("size"))
        If s.DuplicateSameTime Then what.Add(Lang.Tr("time"))
        If s.DuplicateSimilar Then
            what.Clear()
            what.Add(Lang.Tr("similar pictures"))
        End If
        Dim parts As New List(Of String) From {Lang.Tr("Compares: {0}", String.Join(" + ", what))}
        If s.DuplicateMinKB > 0 Then parts.Add(Lang.Tr("files from {0}", Fmt.Bytes(s.DuplicateMinKB * 1024L)))
        parts.Add(If(s.DuplicateOnlyTypes, Lang.Tr("chosen file types"), Lang.Tr("all files")))
        If Not s.DuplicateSubfolders Then parts.Add(Lang.Tr("without subfolders"))
        If s.DuplicateExclude.Count > 0 Then parts.Add(Lang.Tr("{0} folder(s) skipped", s.DuplicateExclude.Count))
        Return String.Join("  ·  ", parts)
    End Function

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
            ' similar pictures: keep the best one (most pixels, then the biggest file); copies: keep the oldest
            Dim oldest = If(_similar,
                            rows.OrderByDescending(Function(i) CLng(DirectCast(i.Tag, FileEntry).Width) * DirectCast(i.Tag, FileEntry).Height).ThenByDescending(Function(i) DirectCast(i.Tag, FileEntry).Size).FirstOrDefault(),
                            rows.OrderBy(Function(i) DirectCast(i.Tag, FileEntry).Modified).FirstOrDefault())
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
        Dim opts As DuplicateOptions = AppSettings.Current.DuplicateOptions()
        Dim groups As List(Of DuplicateGroup) = Nothing
        Dim stats As New DuplicateStats()
        Dim similar As Boolean = opts.SimilarPictures
        Dim ok = Await RunAsync(Sub(ct)
                                    If similar Then
                                        groups = FindSimilar(folders, opts, stats, ct)
                                        Return
                                    End If
                                    groups = DuplicateCore.Find(folders, opts, Sub(p, pc)
                                                                                      If pc > 0 Then
                                                                                          SetProgress(pc)
                                                                                          SetStatus(Lang.Tr("Comparing... {0} %", pc))
                                                                                      Else
                                                                                          SetStatus(Lang.Tr("Listing files... {0}", p))
                                                                                      End If
                                                                                  End Sub, ct, stats)
                                End Sub, Lang.Tr("Listing files..."))
        Log.Write(String.Format("Duplicate Files: {0} folder(s) from {1}; compared {2} files, {3} with a possible copy; skipped {4} too small (under {5}), {6} of other types, {7} unreadable files, {8} unreadable folders; {9} group(s). Content={10} Name={11} Size={12} Time={13} Subfolders={14} Similar={15}/{16}",
                                stats.Folders, String.Join(" | ", folders), stats.Compared, stats.Candidates, stats.TooSmall, Fmt.Bytes(opts.MinBytes), stats.OtherType,
                                stats.Unreadable, stats.UnreadableFolders, If(groups Is Nothing, 0, groups.Count), opts.SameContent, opts.SameName, opts.SameSize, opts.SameTime, opts.IncludeSubfolders, opts.SimilarPictures, opts.SimilarLevel))
        If Not ok Then Return
        _byContent = opts.SameContent OrElse similar
        _similar = similar
        _filling = True
        _list.BeginUpdate()
        _list.Items.Clear()
        _list.Groups.Clear()
        Dim n As Integer = 0
        For Each g In groups.Take(2000)
            n += 1
            Dim lg As New ListViewGroup(If(similar, Lang.Tr("Group {0}: {1} similar pictures", n, g.Files.Count),
                                        If(_byContent, Lang.Tr("Group {0}: {1} copies of {2}", n, g.Files.Count, Fmt.Bytes(g.Size)),
                                           Lang.Tr("Group {0}: {1} files", n, g.Files.Count))))
            _list.Groups.Add(lg)
            Dim first As Boolean = True
            For Each f In g.Files
                Dim it As New ListViewItem(Path.GetFileName(f.FullPath), lg) With {.Tag = f, .Checked = Not first}
                Dim sizeText As String = Fmt.Bytes(f.Size) & If(f.Width > 0, "  ·  " & f.Width & "×" & f.Height, "")
                it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = sizeText, .Tag = CLng(f.Size)})
                it.SubItems.Add(f.Modified.ToString("g"))
                it.SubItems.Add(Path.GetDirectoryName(f.FullPath))
                If first Then it.ForeColor = UiTheme.Good
                _list.Items.Add(it)
                first = False
            Next
        Next
        _list.EndUpdate()
        _filling = False
        _previewPane.Visible = groups.Any(Function(g) g.Files.Any(Function(f) IsPicture(f.FullPath)))
        ShowPreview()
        ' what was looked at, so an empty result can be understood (e.g. everything was under the size limit)
        Dim looked As String = Lang.Tr("Compared {0} files in {1} folders.", Fmt.Number(stats.Compared), Fmt.Number(stats.Folders))
        If stats.TooSmall > 0 Then looked &= " " & Lang.Tr("{0} smaller than {1} skipped.", Fmt.Number(stats.TooSmall), Fmt.Bytes(opts.MinBytes))
        If stats.OtherType > 0 Then looked &= " " & Lang.Tr("{0} of other file types skipped.", Fmt.Number(stats.OtherType))
        If stats.Unreadable > 0 Then looked &= " " & Lang.Tr("{0} could not be read.", Fmt.Number(stats.Unreadable))
        If groups.Count = 0 Then
            SetStatus(Lang.Tr("No duplicate files found.") & "  " & looked, UiTheme.Good)
        Else
            SetStatus(Lang.Tr("{0} group(s) of duplicates; {1} can be freed.", groups.Count, Fmt.Bytes(groups.Sum(Function(g) g.Wasted))) & "  " & looked, UiTheme.Accent)
        End If
        _delete.Enabled = _list.CheckedItems.Count > 0
    End Sub

    Private Shared Function IsPicture(p As String) As Boolean
        Return SimilarPictures.PictureExtensions.Contains(Path.GetExtension(p).TrimStart("."c))
    End Function

    Private Sub ShowPreview()
        If Not _previewPane.Visible Then Return
        Dim f As FileEntry = Nothing
        If _list.SelectedItems.Count > 0 Then f = TryCast(_list.SelectedItems(0).Tag, FileEntry)
        Dim old = _preview.Image
        _preview.Image = Nothing
        old?.Dispose()
        If f Is Nothing OrElse Not IsPicture(f.FullPath) Then
            _previewInfo.Text = Lang.Tr("Select a picture to see it here.")
            Return
        End If
        _preview.Image = PicturePrints.Preview(f.FullPath, 900)
        _previewInfo.Text = Path.GetFileName(f.FullPath) & Environment.NewLine & Fmt.Bytes(f.Size) &
                            If(f.Width > 0, "  ·  " & f.Width & "×" & f.Height, If(_preview.Image IsNot Nothing, "", "  ·  " & Lang.Tr("cannot be shown")))
    End Sub

    ''' <summary>Similar pictures: fingerprints of every picture (several at a time, remembered between searches), then grouped.</summary>
    Private Function FindSimilar(folders As List(Of String), opts As DuplicateOptions, stats As DuplicateStats, ct As CancellationToken) As List(Of DuplicateGroup)
        ' only picture types (the user's chosen types too, when set)
        Dim types As New HashSet(Of String)(SimilarPictures.PictureExtensions, StringComparer.OrdinalIgnoreCase)
        If opts.Extensions.Count > 0 Then types.IntersectWith(opts.Extensions)
        opts.Extensions = types
        SetStatus(Lang.Tr("Listing files..."))
        Dim files = DuplicateCore.ListFiles(folders, opts, Sub(p, pc) SetStatus(Lang.Tr("Listing files... {0}", p)), ct, stats)
        Dim cacheFile As String = Path.Combine(AppSettings.DataFolder(), "picture-prints.txt")
        Dim cache = SimilarPictures.LoadCache(cacheFile)
        Dim prints(files.Count - 1) As PicturePrint
        Dim done As Integer = 0
        Dim unreadable As Integer = 0
        Dim po As New ParallelOptions With {.CancellationToken = ct, .MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount \ 2, 1, 4)}
        Parallel.For(0, files.Count, po, Sub(i)
                                              Dim f = files(i)
                                              Dim p As PicturePrint
                                              SyncLock cache
                                                  p = SimilarPictures.Cached(cache, f)
                                              End SyncLock
                                              If p Is Nothing Then
                                                  p = PicturePrints.Make(f.FullPath)
                                                  If p IsNot Nothing Then SimilarPictures.Remember(cache, f, p) Else Interlocked.Increment(unreadable)
                                              End If
                                              prints(i) = p
                                              Dim d As Integer = Interlocked.Increment(done)
                                              If d Mod 20 = 0 OrElse d = files.Count Then
                                                  Dim pc As Integer = Math.Max(1, CInt(d * 100L \ Math.Max(1, files.Count)))
                                                  SetProgress(pc)
                                                  SetStatus(Lang.Tr("Looking at pictures... {0} of {1}", Fmt.Number(d), Fmt.Number(files.Count)))
                                              End If
                                          End Sub)
        ' keep the cache small: only pictures that still exist
        If cache.Count > files.Count + 20000 Then
            Dim keep As New Dictionary(Of String, PicturePrint)(StringComparer.OrdinalIgnoreCase)
            For Each kv In cache
                If File.Exists(kv.Key.Split("|"c)(0)) Then keep(kv.Key) = kv.Value
            Next
            cache = keep
        End If
        SimilarPictures.SaveCache(cacheFile, cache)
        stats.Unreadable = unreadable
        Dim items As New List(Of (File As FileEntry, Print As PicturePrint))
        For i As Integer = 0 To files.Count - 1
            If prints(i) IsNot Nothing Then items.Add((files(i), prints(i)))
        Next
        SetStatus(Lang.Tr("Comparing pictures..."))
        Return SimilarPictures.Group(items, SimilarPictures.MaxDistance(opts.SimilarLevel))
    End Function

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
        Dim question As String = Lang.Tr("Move {0} copies ({1}) to the Recycle Bin?", items.Count, Fmt.Bytes(total))
        If _similar Then
            question &= vbCrLf & vbCrLf & Lang.Tr("These pictures look the same but are not identical files. Look at them in the preview before you remove them.")
        ElseIf Not _byContent Then
            question &= vbCrLf & vbCrLf & Lang.Tr("The content of these files was not compared, so they may not be copies.")
        End If
        If Not Confirm(question, Not _byContent OrElse _similar) Then Return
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
