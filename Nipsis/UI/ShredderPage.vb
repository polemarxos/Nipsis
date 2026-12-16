Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>File Shredder: deletes files and folders so they cannot be recovered.</summary>
Public Class ShredderPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _passes As New NumericUpDown With {.Minimum = 1, .Maximum = 7, .Width = 56, .Margin = New Padding(4, 6, 12, 0)}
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
        Dim lbl = UiTheme.MakeLabel(Lang.Tr("Passes:"))
        lbl.Margin = New Padding(10, 9, 0, 0)
        Toolbar.Controls.Add(lbl)
        Toolbar.Controls.Add(_passes)
        _passes.Value = AppSettings.Current.ShredPasses
        AddHandler _passes.ValueChanged, Sub()
                                             AppSettings.Current.ShredPasses = CInt(_passes.Value)
                                             AppSettings.Current.Save()
                                         End Sub
        _shred = AddButton(Lang.Tr("Shred"), ButtonKind.Danger, ChrW(&HE894), AddressOf Shred)
        DisableWhileBusy(_passes)

        _list = MakeList("Name|260", "Size|110|r", "Location|520")
        _list.MultiSelect = True
        Dim note = UiTheme.MakeLabel(Lang.Tr("On SSDs the drive itself can keep hidden copies of old data, so shredding there is not a full guarantee; encrypting sensitive files is the stronger protection. One pass is enough on modern drives, and each extra pass only adds wear to an SSD."), True)
        note.AutoSize = False
        note.Dock = DockStyle.Bottom
        note.Height = 44
        note.Padding = New Padding(0, 8, 0, 0)
        Body.Controls.Add(Framed(_list))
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

    ''' <summary>Drive roots, Windows, Program Files and the user profile itself are refused.</summary>
    Private Shared Function IsProtected(p As String) As Boolean
        Dim full As String = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))
        If Path.GetPathRoot(full).TrimEnd("\"c).Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
        For Each sf In {Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                        Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData,
                        Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments}
            Dim f As String = Environment.GetFolderPath(sf)
            If f <> "" AndAlso Path.TrimEndingDirectorySeparator(f).Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
            If (sf = Environment.SpecialFolder.Windows OrElse sf = Environment.SpecialFolder.ProgramFiles OrElse sf = Environment.SpecialFolder.ProgramFilesX86) _
               AndAlso f <> "" AndAlso full.StartsWith(f & "\", StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Private Async Sub Shred()
        Dim paths = _list.Items.Cast(Of ListViewItem)().Select(Function(i) CStr(i.Tag)).ToList()
        If paths.Count = 0 Then Return
        If Not Confirm(Lang.Tr("Shred {0} item(s)? They will be gone for good and cannot be restored, not even from the Recycle Bin.", paths.Count), True) Then Return
        Dim passes As Integer = CInt(_passes.Value)
        Dim res As ShredResult = Nothing
        Dim ok = Await RunAsync(Sub(ct) res = ShredderCore.ShredPaths(paths, passes, Sub(f) SetStatus(Lang.Tr("Shredding {0}...", Path.GetFileName(f))), ct),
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
