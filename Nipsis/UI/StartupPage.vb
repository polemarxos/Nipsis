Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Startup Manager: programs that start with Windows, switched on/off like in Task Manager.</summary>
Public Class StartupPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _enable As FlatButton
    Private ReadOnly _disable As FlatButton
    Private ReadOnly _delete As FlatButton
    Private _loaded As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Startup Manager"), Lang.Tr("Programs that start when you sign in. Disabling one is safe and can be undone at any time (here or in Task Manager)."), ChrW(&HE7E8))
        _enable = AddButton(Lang.Tr("Enable"), ButtonKind.Neutral, ChrW(&HE73E), Sub() Switch(True))
        _disable = AddButton(Lang.Tr("Disable"), ButtonKind.Primary, ChrW(&HE71A), Sub() Switch(False))
        _delete = AddButton(Lang.Tr("Delete"), ButtonKind.Danger, ChrW(&HE74D), AddressOf DeleteSelected)
        AddButton(Lang.Tr("Open file location"), ButtonKind.Neutral, ChrW(&HE838), Sub()
                                                                                    Dim it = Selected().FirstOrDefault()
                                                                                    If it IsNot Nothing Then OpenInExplorer(If(it.ExePath <> "", it.ExePath, it.Location))
                                                                                End Sub)
        AddButton(Lang.Tr("Refresh"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf LoadList)
        _list = MakeList("Program|220", "Publisher|170", "Status|100", "Started from|190", "Command|420")
        _list.MultiSelect = True
        AddHandler _list.SelectedIndexChanged, Sub() UpdateButtons()
        Body.Controls.Add(Framed(_list))
        UpdateButtons()
    End Sub

    Public Overrides Sub OnShown()
        If Not _loaded Then LoadList()
    End Sub

    Private Function Selected() As List(Of StartupItem)
        Return _list.SelectedItems.Cast(Of ListViewItem)().Select(Function(i) DirectCast(i.Tag, StartupItem)).ToList()
    End Function

    Private Sub UpdateButtons()
        Dim sel = Selected()
        _enable.Enabled = sel.Any(Function(s) Not s.Enabled)
        _disable.Enabled = sel.Any(Function(s) s.Enabled)
        _delete.Enabled = sel.Count > 0
    End Sub

    Private Async Sub LoadList()
        _loaded = True
        Dim items As List(Of StartupItem) = Nothing
        Dim ok = Await RunAsync(Sub(ct) items = StartupCore.LoadAll(), Lang.Tr("Reading startup programs..."))
        If Not ok Then Return
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each s In items.OrderBy(Function(x) x.Name, StringComparer.CurrentCultureIgnoreCase)
            Dim it As New ListViewItem(s.Name) With {.Tag = s}
            it.SubItems.Add(s.Publisher)
            it.SubItems.Add("")
            it.SubItems.Add(Lang.Tr(s.Source))
            it.SubItems.Add(s.Command)
            ShowState(it)
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        Dim on_ As Integer = items.Where(Function(x) x.Enabled).Count()
        SetStatus(Lang.Tr("{0} startup program(s), {1} enabled.", items.Count, on_))
        UpdateButtons()
    End Sub

    Private Sub ShowState(it As ListViewItem)
        Dim s = DirectCast(it.Tag, StartupItem)
        If s.FileMissing Then
            it.SubItems(2).Text = Lang.Tr("File missing")
            it.ForeColor = UiTheme.Warn
        Else
            it.SubItems(2).Text = If(s.Enabled, Lang.Tr("Enabled"), Lang.Tr("Disabled"))
            it.ForeColor = If(s.Enabled, UiTheme.Text, UiTheme.SubText)
        End If
    End Sub

    Private Sub Switch(enabled As Boolean)
        For Each it As ListViewItem In _list.SelectedItems
            Dim s = DirectCast(it.Tag, StartupItem)
            If s.Enabled = enabled Then Continue For
            Try
                StartupCore.SetEnabled(s, enabled)
                ShowState(it)
            Catch ex As Exception
                SetStatus(ex.Message, UiTheme.Danger)
                Log.Write("Could not switch " & s.Name, ex)
            End Try
        Next
        UpdateButtons()
        SetStatus(If(enabled, Lang.Tr("Enabled. It starts with Windows again from the next sign-in."), Lang.Tr("Disabled. It no longer starts with Windows from the next sign-in.")), UiTheme.Good)
    End Sub

    Private Sub DeleteSelected()
        Dim items = _list.SelectedItems.Cast(Of ListViewItem)().ToList()
        If items.Count = 0 Then Return
        If Not Confirm(Lang.Tr("Delete {0} startup entry(ies) for good? Disabling is safer and can be undone.", items.Count), True) Then Return
        For Each it In items
            Try
                StartupCore.Delete(DirectCast(it.Tag, StartupItem))
                _list.Items.Remove(it)
            Catch ex As Exception
                SetStatus(ex.Message, UiTheme.Danger)
            End Try
        Next
        UpdateButtons()
    End Sub
End Class
