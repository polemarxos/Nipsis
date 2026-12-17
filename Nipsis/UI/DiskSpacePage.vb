Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Disk Space Analyzer: which folders, files and file types take up the space.</summary>
Public Class DiskSpacePage
    Inherits ToolPage

    Private ReadOnly _drive As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 260, .Margin = New Padding(0, 4, 8, 0)}
    Private ReadOnly _tree As New TreeView With {.Dock = DockStyle.Fill, .HideSelection = False, .FullRowSelect = True, .ShowLines = False, .ItemHeight = 24}
    Private ReadOnly _files As ListView
    Private ReadOnly _types As ListView
    Private ReadOnly _right As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}
    Private ReadOnly _btnFiles As FlatButton
    Private ReadOnly _btnTypes As FlatButton
    Private ReadOnly _filesBox As Panel
    Private ReadOnly _typesBox As Panel
    Private _result As DiskScanResult

    Public Sub New()
        MyBase.New(Lang.Tr("Disk Space Analyzer"), Lang.Tr("Shows what takes up the space on a drive or in a folder: the biggest folders, the largest files and the file types. Nothing is changed."), ChrW(&HEDA2))
        Toolbar.Controls.Add(_drive)
        DisableWhileBusy(_drive)
        AddButton(Lang.Tr("Choose folder"), ButtonKind.Neutral, ChrW(&HE8B7), AddressOf ChooseFolder)
        AddButton(Lang.Tr("Analyze"), ButtonKind.Primary, ChrW(&HE721), AddressOf Analyze)
        AddButton(Lang.Tr("Open in Explorer"), ButtonKind.Neutral, ChrW(&HE838), AddressOf OpenSelected, False)

        _files = MakeList("File|300", "Size|100|r", "Modified|140", "Folder|420")
        _types = MakeList("Type|140", "Size|110|r", "Files|90|r", "Share|90|r")
        AddHandler _files.DoubleClick, AddressOf OpenSelected
        AddHandler _tree.NodeMouseDoubleClick, Sub(s, e) OpenInExplorer(DirectCast(e.Node.Tag, FolderNode).FullPath)
        AddHandler _tree.BeforeExpand, AddressOf OnExpand

        ' two views on the right, switched with buttons (tab controls can't be coloured for the dark theme)
        _filesBox = Framed(_files)
        _typesBox = Framed(_types)
        _typesBox.Visible = False
        Dim switcher As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .Padding = New Padding(0, 0, 0, 8), .BackColor = Color.Transparent}
        _btnFiles = New FlatButton(Lang.Tr("Largest files"), ButtonKind.Primary) With {.Height = 30, .Margin = New Padding(0, 0, 6, 0)}
        _btnTypes = New FlatButton(Lang.Tr("File types"), ButtonKind.Neutral) With {.Height = 30}
        AddHandler _btnFiles.Click, Sub() ShowView(True)
        AddHandler _btnTypes.Click, Sub() ShowView(False)
        switcher.Controls.Add(_btnFiles)
        switcher.Controls.Add(_btnTypes)
        _right.Controls.Add(_filesBox)
        _right.Controls.Add(_typesBox)
        _right.Controls.Add(switcher)

        Dim split As New SplitContainer With {.Dock = DockStyle.Fill, .SplitterWidth = 8}
        split.Panel1.Controls.Add(Framed(_tree))
        split.Panel2.Controls.Add(_right)
        split.Panel1.BackColor = Color.Transparent
        split.Panel2.BackColor = Color.Transparent
        AddHandler split.HandleCreated, Sub()
                                            Try
                                                split.SplitterDistance = CInt(split.Width * 0.42)
                                            Catch
                                            End Try
                                        End Sub
        Body.Controls.Add(split)
        FillDrives()
        SetStatus(Lang.Tr("Choose a drive or a folder and press Analyze."))
    End Sub

    Private Sub ShowView(files As Boolean)
        _filesBox.Visible = files
        _typesBox.Visible = Not files
        _btnFiles.Kind = If(files, ButtonKind.Primary, ButtonKind.Neutral)
        _btnTypes.Kind = If(files, ButtonKind.Neutral, ButtonKind.Primary)
        _btnFiles.Invalidate()
        _btnTypes.Invalidate()
    End Sub

    Private Sub FillDrives()
        _drive.Items.Clear()
        For Each d In DiskSpaceCore.Drives()
            ' a USB stick or card reader can disappear between listing and reading it: skip it then
            Try
                Dim label As String = d.Name.TrimEnd("\"c)
                If d.VolumeLabel <> "" Then label &= " " & d.VolumeLabel
                label &= "  -  " & Lang.Tr("{0} free of {1}", Fmt.Bytes(d.AvailableFreeSpace), Fmt.Bytes(d.TotalSize))
                _drive.Items.Add(New KeyValuePair(Of String, String)(d.RootDirectory.FullName, label))
            Catch ex As Exception
                Log.Write("Skipped drive " & d.Name, ex)
            End Try
        Next
        _drive.DisplayMember = "Value"
        If _drive.Items.Count > 0 Then _drive.SelectedIndex = 0
    End Sub

    Private Sub ChooseFolder()
        Using d As New FolderBrowserDialog With {.Description = Lang.Tr("Folder to analyze"), .UseDescriptionForTitle = True}
            If d.ShowDialog(FindForm()) = DialogResult.OK Then
                Dim kv As New KeyValuePair(Of String, String)(d.SelectedPath, d.SelectedPath)
                _drive.Items.Add(kv)
                _drive.SelectedItem = kv
                Analyze()
            End If
        End Using
    End Sub

    Private Async Sub Analyze()
        If _drive.SelectedItem Is Nothing Then Return
        Dim root As String = DirectCast(_drive.SelectedItem, KeyValuePair(Of String, String)).Key
        Dim res As DiskScanResult = Nothing
        Dim ok = Await RunAsync(Sub(ct) res = DiskSpaceCore.Scan(root, 200, Sub(folder, bytes) SetStatus(Lang.Tr("{0} read... {1}", Fmt.Bytes(bytes), folder)), ct),
                                Lang.Tr("Analyzing..."))
        If Not ok Then Return
        _result = res
        ShowResult()
    End Sub

    Private Sub ShowResult()
        _tree.BeginUpdate()
        _tree.Nodes.Clear()
        Dim rootNode = MakeNode(_result.Root, _result.Root.Size)
        _tree.Nodes.Add(rootNode)
        rootNode.Expand()
        _tree.EndUpdate()

        _files.BeginUpdate()
        _files.Items.Clear()
        For Each f In _result.LargestFiles
            Dim it As New ListViewItem(Path.GetFileName(f.FullPath)) With {.Tag = f.FullPath}
            it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = Fmt.Bytes(f.Size), .Tag = CLng(f.Size)})
            it.SubItems.Add(f.Modified.ToString("g"))
            it.SubItems.Add(Path.GetDirectoryName(f.FullPath))
            _files.Items.Add(it)
        Next
        _files.EndUpdate()

        _types.BeginUpdate()
        _types.Items.Clear()
        Dim total As Long = Math.Max(1, _result.Root.Size)
        For Each t In _result.ByExtension.Take(300)
            Dim it As New ListViewItem(If(t.Extension = "(none)", Lang.Tr("(no extension)"), t.Extension))
            it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = Fmt.Bytes(t.Size), .Tag = CLng(t.Size)})
            it.SubItems.Add(Fmt.Number(t.Count))
            it.SubItems.Add((t.Size * 100.0 / total).ToString("0.0") & " %")
            _types.Items.Add(it)
        Next
        _types.EndUpdate()
        Dim msg As String = Lang.Tr("{0} in {1} files.", Fmt.Bytes(_result.Root.Size), Fmt.Number(_result.Root.FileCount))
        If _result.SkippedFolders > 0 Then msg &= " " & Lang.Tr("{0} folder(s) could not be read.", _result.SkippedFolders)
        SetStatus(msg, UiTheme.Accent)
    End Sub

    Private Function MakeNode(n As FolderNode, parentSize As Long) As TreeNode
        Dim pct As Double = If(parentSize > 0, n.Size * 100.0 / parentSize, 0)
        Dim tn As New TreeNode(n.Name & "   " & Fmt.Bytes(n.Size) & "   (" & pct.ToString("0") & " %)") With {.Tag = n}
        ' children are added when the node opens (a whole drive has too many folders to add at once)
        If n.Children.Count > 0 Then tn.Nodes.Add(New TreeNode("...") With {.Tag = Nothing})
        Return tn
    End Function

    Private Sub OnExpand(sender As Object, e As TreeViewCancelEventArgs)
        If e.Node.Nodes.Count = 1 AndAlso e.Node.Nodes(0).Tag Is Nothing Then
            Dim n = DirectCast(e.Node.Tag, FolderNode)
            _tree.BeginUpdate()
            e.Node.Nodes.Clear()
            For Each c In n.Children.Take(500)
                If c.Size = 0 AndAlso c.Children.Count = 0 Then Continue For
                e.Node.Nodes.Add(MakeNode(c, n.Size))
            Next
            _tree.EndUpdate()
        End If
    End Sub

    Private Sub OpenSelected()
        If _filesBox.Visible AndAlso _files.SelectedItems.Count > 0 AndAlso _files.Focused Then
            OpenInExplorer(CStr(_files.SelectedItems(0).Tag))
        ElseIf _tree.SelectedNode IsNot Nothing AndAlso _tree.SelectedNode.Tag IsNot Nothing Then
            OpenInExplorer(DirectCast(_tree.SelectedNode.Tag, FolderNode).FullPath)
        ElseIf _files.SelectedItems.Count > 0 Then
            OpenInExplorer(CStr(_files.SelectedItems(0).Tag))
        End If
    End Sub
End Class
