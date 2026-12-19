Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Shortcuts Fixer: finds shortcuts on the desktop and in the Start menu whose target is gone.</summary>
Public Class ShortcutsPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _delete As FlatButton
    Private _scanned As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Shortcuts Fixer"), Lang.Tr("Finds shortcuts on the desktop and in the Start menu that point to programs or files that no longer exist. Removed shortcuts go to the Recycle Bin."), ChrW(&HE71B))
        AddButton(Lang.Tr("Scan"), ButtonKind.Primary, ChrW(&HE721), AddressOf Scan)
        _delete = AddButton(Lang.Tr("Remove ticked"), ButtonKind.Danger, ChrW(&HE74D), AddressOf RemoveTicked)
        _delete.Enabled = False
        AddSelectButtons(Function() _list)
        AddButton(Lang.Tr("Open location"), ButtonKind.Neutral, ChrW(&HE838), Sub()
                                                                               If _list.SelectedItems.Count > 0 Then OpenInExplorer(DirectCast(_list.SelectedItems(0).Tag, BrokenShortcut).LinkPath)
                                                                           End Sub)
        _list = MakeList("Shortcut|240", "Where|120", "Missing target|560")
        _list.CheckBoxes = True
        AddHandler _list.ItemChecked, Sub() _delete.Enabled = _list.CheckedItems.Count > 0 AndAlso Not IsBusy
        AddHandler _list.DoubleClick, Sub()
                                          If _list.SelectedItems.Count > 0 Then OpenInExplorer(DirectCast(_list.SelectedItems(0).Tag, BrokenShortcut).LinkPath)
                                      End Sub
        Body.Controls.Add(Framed(_list))
    End Sub

    Public Overrides Sub OnShown()
        If Not _scanned Then Scan()
    End Sub

    Private Async Sub Scan()
        _scanned = True
        Dim found As List(Of BrokenShortcut) = Nothing
        Dim ok = Await RunAsync(Sub(ct) found = ShortcutsCore.FindBroken(ShortcutsCore.SearchFolders()), Lang.Tr("Looking for broken shortcuts..."))
        If Not ok Then Return
        Log.Write("Shortcuts Fixer: " & found.Count & " broken" & If(ShortcutsCore.ScanNotes.Count > 0, "; not checked or not reported:" & Environment.NewLine & "  " & String.Join(Environment.NewLine & "  ", ShortcutsCore.ScanNotes.Take(200)), ""))
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each b In found
            Dim it As New ListViewItem(Path.GetFileNameWithoutExtension(b.LinkPath)) With {.Tag = b, .Checked = True}
            it.SubItems.Add(Lang.Tr(b.Location))
            it.SubItems.Add(b.TargetPath)
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        _delete.Enabled = _list.CheckedItems.Count > 0
        If found.Count = 0 Then
            SetStatus(Lang.Tr("No broken shortcuts found."), UiTheme.Good)
        Else
            SetStatus(Lang.Tr("{0} broken shortcut(s) found.", found.Count), UiTheme.Warn)
        End If
    End Sub

    Private Sub RemoveTicked()
        Dim items = _list.CheckedItems.Cast(Of ListViewItem)().ToList()
        If items.Count = 0 Then Return
        If Not Confirm(Lang.Tr("Move {0} shortcut(s) to the Recycle Bin?", items.Count)) Then Return
        Dim removed As Integer = 0
        For Each it In items
            Dim b = DirectCast(it.Tag, BrokenShortcut)
            Try
                Recycle(b.LinkPath)
                Log.Write("Broken shortcut removed: " & b.LinkPath)
                _list.Items.Remove(it)
                removed += 1
            Catch ex As Exception
                it.ForeColor = UiTheme.Danger
                Log.Write("Could not remove " & b.LinkPath, ex)
            End Try
        Next
        _delete.Enabled = _list.CheckedItems.Count > 0
        SetStatus(Lang.Tr("{0} shortcut(s) moved to the Recycle Bin.", removed), UiTheme.Good)
    End Sub
End Class
