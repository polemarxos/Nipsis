Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>File Shredder: deletes files and folders so they cannot be recovered.</summary>
Public Class ShredderPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _method As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 250, .Margin = New Padding(4, 5, 12, 0)}
    Private ReadOnly _methodNote As Label

    ''' <summary>Names and one-line explanations of the methods, in ShredMethod order.</summary>
    Private Shared ReadOnly MethodNames As String() = {
        "Quick: 1 pass of random data", "Zeros: 1 pass", "DoD 5220.22-M: 3 passes", "DoD 5220.22-M ECE: 7 passes", "Gutmann: 35 passes"}
    Private Shared ReadOnly MethodNotes As String() = {
        "Recommended. Overwrites everything once with random data. On today's hard disks and SSDs one pass is enough; recovery tools find nothing.",
        "Overwrites once with zeros. Just as fast and effective as Quick on today's drives, but a zero-filled area shows that something was wiped there.",
        "US Department of Defense method: zeros, ones, random. Three times slower; no real gain on drives made after about 2001. Often asked for by company rules.",
        "Extended DoD method: the 3 DoD passes, random, then the 3 DoD passes again. Seven times slower; meant for old drives and strict rules.",
        "Peter Gutmann's 1996 method for old drive types (MFM/RLL). 35 times slower and pointless on modern drives; on an SSD it only causes wear."}
    Private ReadOnly _shred As FlatButton

    Public Sub New()
        MyBase.New(Lang.Tr("File Shredder"), Lang.Tr("Deletes files for good: their content is overwritten before they are removed, so recovery tools cannot bring them back. Drag files or folders here."), ChrW(&HE894))
        AddButton(Lang.Tr("Add files"), ButtonKind.Neutral, ChrW(&HE710), AddressOf AddFiles)
        AddButton(Lang.Tr("Add folder"), ButtonKind.Neutral, ChrW(&HE8B7), AddressOf AddFolder)
        AddButton(Lang.Tr("Remove from list"), ButtonKind.Neutral, ChrW(&HE711), Sub()
                                                                                 For Each it In _list.SelectedItems.Cast(Of ListViewItem)().ToList()
                                                                                     _list.Items.Remove(it)
                                                                                 Next
                                                                                 UpdateState()
                                                                             End Sub)
        AddSelectButtons(Function() _list)
        Dim lbl = UiTheme.MakeLabel(Lang.Tr("Method:"))
        lbl.Margin = New Padding(10, 9, 0, 0)
        Toolbar.Controls.Add(lbl)
        Toolbar.Controls.Add(_method)
        For Each n In MethodNames
            _method.Items.Add(Lang.Tr(n))
        Next
        _method.SelectedIndex = AppSettings.Current.ShredMethod
        _shred = AddButton(Lang.Tr("Shred"), ButtonKind.Danger, ChrW(&HE894), AddressOf Shred)
        DisableWhileBusy(_method)
        _methodNote = UiTheme.MakeLabel(Lang.Tr(MethodNotes(_method.SelectedIndex)), True)
        AddHandler _method.SelectedIndexChanged, Sub()
                                                     AppSettings.Current.ShredMethod = _method.SelectedIndex
                                                     AppSettings.Current.Save()
                                                     _methodNote.Text = Lang.Tr(MethodNotes(_method.SelectedIndex))
                                                 End Sub

        _list = MakeList("Name|260", "Size|110|r", "Location|520")
        _list.MultiSelect = True
        Dim note = UiTheme.MakeLabel(Lang.Tr("On SSDs the drive itself can keep hidden copies of old data, so shredding there is not a full guarantee; encrypting sensitive files is the stronger protection. One pass is enough on modern drives, and each extra pass only adds wear to an SSD."), True)
        note.AutoSize = False
        note.Dock = DockStyle.Bottom
        note.Height = 44
        note.Padding = New Padding(0, 8, 0, 0)
        _methodNote.AutoSize = False
        _methodNote.Dock = DockStyle.Bottom
        _methodNote.Height = 30
        _methodNote.Padding = New Padding(0, 8, 0, 0)
        Body.Controls.Add(Framed(_list))
        Body.Controls.Add(_methodNote)
        Body.Controls.Add(note)
        FileDrop.Enable(_list, AddressOf AddPaths)
        UpdateState()
    End Sub

    Private Sub UpdateState()
        _shred.Enabled = _list.Items.Count > 0 AndAlso Not IsBusy
        If _list.Items.Count = 0 Then
            SetStatus(Lang.Tr("Add files or folders to shred, or drag them onto the list."))
        Else
            SetStatus(Lang.Tr("{0} item(s) in the list.", _list.Items.Count))
        End If
    End Sub

    Private Sub AddFiles()
        Using d As New OpenFileDialog With {.Multiselect = True, .Title = Lang.Tr("Files to shred")}
            If d.ShowDialog(FindForm()) = DialogResult.OK Then AddPaths(d.FileNames.ToList())
        End Using
    End Sub

    Private Sub AddFolder()
        Using d As New FolderBrowserDialog With {.Description = Lang.Tr("Folder to shred"), .UseDescriptionForTitle = True}
            If d.ShowDialog(FindForm()) = DialogResult.OK Then AddPaths(New List(Of String) From {d.SelectedPath})
        End Using
    End Sub

    Private Sub AddPaths(paths As List(Of String))
        Dim existing = New HashSet(Of String)(_list.Items.Cast(Of ListViewItem)().Select(Function(i) CStr(i.Tag)), StringComparer.OrdinalIgnoreCase)
        For Each p In paths
            If existing.Contains(p) Then Continue For
            If Not File.Exists(p) AndAlso Not Directory.Exists(p) Then Continue For
            If IsProtected(p) Then
                MessageBox.Show(FindForm(), Lang.Tr("{0} is a system or drive folder and cannot be shredded.", p), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Continue For
            End If
            Dim isDir As Boolean = Directory.Exists(p)
            Dim it As New ListViewItem(Path.GetFileName(Path.TrimEndingDirectorySeparator(p))) With {.Tag = p}
            it.SubItems.Add(If(isDir, Lang.Tr("Folder"), Fmt.Bytes(New FileInfo(p).Length)))
            it.SubItems.Add(Path.GetDirectoryName(p))
            _list.Items.Add(it)
        Next
        UpdateState()
    End Sub

    ''' <summary>Drive roots, Windows, Program Files, the user profile and its main folders are refused.</summary>
    Private Shared Function IsProtected(p As String) As Boolean
        Return CleanerCore.IsProtectedPath(p)
    End Function

    Private Async Sub Shred()
        Dim paths = _list.Items.Cast(Of ListViewItem)().Select(Function(i) CStr(i.Tag)).ToList()
        If paths.Count = 0 Then Return
        If Not Confirm(Lang.Tr("Shred {0} item(s)? They will be gone for good and cannot be restored, not even from the Recycle Bin.", paths.Count), True) Then Return
        Dim method As ShredMethod = CType(_method.SelectedIndex, ShredMethod)
        Dim res As ShredResult = Nothing
        Dim ok = Await RunAsync(Sub(ct) res = ShredderCore.ShredPaths(paths, method, Sub(f) SetStatus(Lang.Tr("Shredding {0}...", Path.GetFileName(f))), ct),
                                Lang.Tr("Shredding..."))
        For Each it In _list.Items.Cast(Of ListViewItem)().ToList()
            Dim p As String = CStr(it.Tag)
            If Not File.Exists(p) AndAlso Not Directory.Exists(p) Then _list.Items.Remove(it)
        Next
        _shred.Enabled = _list.Items.Count > 0
        If ok AndAlso res IsNot Nothing Then
            Log.Write("Shredded " & res.Files & " file(s), " & res.Failed.Count & " failed")
            If res.Failed.Count = 0 Then
                SetStatus(Lang.Tr("{0} file(s) shredded ({1}).", res.Files, Fmt.Bytes(res.Bytes)), UiTheme.Good)
            Else
                SetStatus(Lang.Tr("{0} file(s) shredded; {1} could not be (in use or no permission).", res.Files, res.Failed.Count), UiTheme.Warn)
            End If
        End If
    End Sub
End Class
