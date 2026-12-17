Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Context Menu Manager: turns right-click menu entries off and on again.</summary>
Public Class ContextMenuPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _enable As FlatButton
    Private ReadOnly _disable As FlatButton
    Private ReadOnly _showWindows As New CheckBox With {.AutoSize = True, .Margin = New Padding(6, 8, 8, 0)}
    Private _all As List(Of ContextEntry)
    Private _loaded As Boolean
    Private _needsRestart As Boolean
    Private ReadOnly _restart As FlatButton

    Public Sub New()
        MyBase.New(Lang.Tr("Context Menu Manager"), Lang.Tr("Entries programs add to the right-click menu of files, folders and drives. Turning one off hides it; nothing is deleted. On Windows 11 they appear under ""Show more options""."), ChrW(&HE8FD))
        _enable = AddButton(Lang.Tr("Enable"), ButtonKind.Neutral, ChrW(&HE73E), Sub() Switch(True))
        _disable = AddButton(Lang.Tr("Disable"), ButtonKind.Primary, ChrW(&HE71A), Sub() Switch(False))
        AddButton(Lang.Tr("Refresh"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf LoadList)
        _restart = AddButton(Lang.Tr("Restart Explorer"), ButtonKind.Neutral, ChrW(&HE777), AddressOf RestartExplorer)
        AddSelectButtons(Function() _list)
        _showWindows.Text = Lang.Tr("Show Windows entries")
        Toolbar.Controls.Add(_showWindows)
        AddHandler _showWindows.CheckedChanged, Sub() Fill()
        _list = MakeList("Entry|240", "Appears on|130", "Type|110", "Status|90", "Program|440")
        _list.MultiSelect = True
        AddHandler _list.SelectedIndexChanged, Sub() UpdateButtons()
        Body.Controls.Add(Framed(_list))
        UpdateButtons()
    End Sub

    Public Overrides Sub OnShown()
        If Not _loaded Then LoadList()
    End Sub

    Private Sub UpdateButtons()
        Dim sel = _list.SelectedItems.Cast(Of ListViewItem)().Select(Function(i) DirectCast(i.Tag, ContextEntry)).ToList()
        _enable.Enabled = sel.Any(Function(s) Not s.Enabled)
        _disable.Enabled = sel.Any(Function(s) s.Enabled)
    End Sub

    Private Async Sub LoadList()
        _loaded = True
        Dim all As List(Of ContextEntry) = Nothing
        If Not Await RunAsync(Sub(ct) all = ContextMenuCore.LoadAll(), Lang.Tr("Reading the right-click menu...")) Then Return
        _all = all
        Fill()
    End Sub

    Private Sub Fill()
        If _all Is Nothing Then Return
        _list.BeginUpdate()
        _list.Items.Clear()
        Dim shown = _all.Where(Function(x) _showWindows.Checked OrElse Not x.IsWindows).
                         OrderBy(Function(x) x.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
        For Each e In shown
            Dim it As New ListViewItem(e.Name) With {.Tag = e}
            it.SubItems.Add(Lang.Tr(e.Scope))
            it.SubItems.Add(If(e.IsHandler, Lang.Tr("Extension"), Lang.Tr("Command")))
            it.SubItems.Add("")
            it.SubItems.Add(e.Target)
            ShowState(it)
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        SetStatus(Lang.Tr("{0} entries shown.", shown.Count))
        UpdateButtons()
    End Sub

    Private Sub ShowState(it As ListViewItem)
        Dim e = DirectCast(it.Tag, ContextEntry)
        it.SubItems(3).Text = If(e.Enabled, Lang.Tr("Enabled"), Lang.Tr("Disabled"))
        it.ForeColor = If(e.Enabled, UiTheme.Text, UiTheme.SubText)
    End Sub

    Private Sub Switch(enabled As Boolean)
        For Each it As ListViewItem In _list.SelectedItems
            Dim e = DirectCast(it.Tag, ContextEntry)
            If e.Enabled = enabled Then Continue For
            Try
                ContextMenuCore.SetEnabled(e, enabled)
                If e.IsHandler Then _needsRestart = True
                ShowState(it)
            Catch ex As Exception
                SetStatus(ex.Message, UiTheme.Danger)
                Log.Write("Could not switch " & e.Name, ex)
                Return
            End Try
        Next
        UpdateButtons()
        If _needsRestart Then
            SetStatus(Lang.Tr("Saved. Extensions change after Explorer restarts (Restart Explorer)."), UiTheme.Warn)
        Else
            SetStatus(Lang.Tr("Saved. The menu changes right away."), UiTheme.Good)
        End If
    End Sub

    Private Async Sub RestartExplorer()
        If Not Confirm(Lang.Tr("Restart Explorer now? The taskbar and open Explorer windows close for a moment.")) Then Return
        If Await RunAsync(Sub(ct) ContextMenuCore.RestartExplorer(), Lang.Tr("Restarting Explorer...")) Then
            _needsRestart = False
            SetStatus(Lang.Tr("Explorer restarted."), UiTheme.Good)
        End If
    End Sub
End Class
