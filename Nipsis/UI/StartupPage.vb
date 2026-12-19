Imports System.Drawing
Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' Startup Manager: programs, scheduled tasks and services that start with Windows, switched on/off in ways that
''' can always be undone (programs like Task Manager does it, tasks like Task Scheduler, services with their old
''' start type remembered).
''' </summary>
Public Class StartupPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _enable As FlatButton
    Private ReadOnly _disable As FlatButton
    Private ReadOnly _delete As FlatButton
    Private ReadOnly _hideMs As New CheckBox With {.AutoSize = True, .Margin = New Padding(6, 8, 8, 0)}
    Private _all As List(Of StartupItem)
    Private _loaded As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Startup Manager"), Lang.Tr("Programs, scheduled tasks and services that start with Windows. Disabling one is safe and can be undone at any time."), ChrW(&HE7E8))
        _enable = AddButton(Lang.Tr("Enable"), ButtonKind.Neutral, ChrW(&HE73E), Sub() Switch(True))
        _disable = AddButton(Lang.Tr("Disable"), ButtonKind.Primary, ChrW(&HE71A), Sub() Switch(False))
        _delete = AddButton(Lang.Tr("Delete"), ButtonKind.Danger, ChrW(&HE74D), AddressOf DeleteSelected)
        AddButton(Lang.Tr("Open file location"), ButtonKind.Neutral, ChrW(&HE838), Sub()
                                                                                    Dim it = Selected().FirstOrDefault()
                                                                                    If it IsNot Nothing Then OpenInExplorer(If(it.ExePath <> "", it.ExePath, it.Location))
                                                                                End Sub)
        AddButton(Lang.Tr("Refresh"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf LoadList)
        AddSelectButtons(Function() _list)
        _hideMs.Text = Lang.Tr("Hide Microsoft entries")
        _hideMs.Checked = AppSettings.Current.StartupHideMicrosoft
        Toolbar.Controls.Add(_hideMs)
        AddHandler _hideMs.CheckedChanged, Sub()
                                               AppSettings.Current.StartupHideMicrosoft = _hideMs.Checked
                                               AppSettings.Current.Save()
                                               Fill()
                                           End Sub
        _list = MakeList("Name|240", "Publisher|170", "Status|130", "Started from|200", "Command|420")
        _list.MultiSelect = True
        _list.SmallImageList = _icons
        AddHandler _list.SelectedIndexChanged, Sub() UpdateButtons()
        Body.Controls.Add(Framed(_list))
        UpdateButtons()
    End Sub

    Public Overrides Sub OnShown()
        If Not _loaded Then LoadList()
    End Sub

    Private Function Selected() As List(Of StartupItem)
        Return _list.SelectedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).Select(Function(i) DirectCast(i.Tag, StartupItem)).ToList()
    End Function

    Private Sub UpdateButtons()
        If IsBusy Then Return
        Dim sel = Selected()
        _enable.Enabled = sel.Any(Function(s) Not s.Enabled)
        _disable.Enabled = sel.Any(Function(s) s.Enabled)
        _delete.Enabled = sel.Any(Function(s) s.Kind <> StartupKind.Service)
    End Sub

    Private ReadOnly _icons As New ImageList With {.ColorDepth = ColorDepth.Depth32Bit}

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        If _icons.Images.Count = 0 Then
            Dim px As Integer = CInt(20 * DeviceDpi / 96.0)
            _icons.ImageSize = New Size(px, px)
        End If
    End Sub

    Private Async Sub LoadList()
        _loaded = True
        Dim items As List(Of StartupItem) = Nothing
        Dim icons As New Dictionary(Of String, Bitmap)(StringComparer.OrdinalIgnoreCase)
        Dim px As Integer = _icons.ImageSize.Width
        Dim ok = Await RunAsync(Sub(ct)
                                    items = StartupCore.LoadAll()
                                    ' each program's own icon, read once per file
                                    For Each it In items
                                        If it.ExePath = "" OrElse icons.ContainsKey(it.ExePath) Then Continue For
                                        Dim b = ProgramIcons.LoadForStartup(it.ExePath, it.Name, px)
                                        If b IsNot Nothing Then icons(it.ExePath) = b
                                    Next
                                    Dim noIcon = items.Where(Function(x) x.ExePath = "" OrElse Not icons.ContainsKey(x.ExePath)).
                                                       Select(Function(x) x.Name & " -> " & If(x.ExePath = "", "(no file in: " & x.Command & ")", x.ExePath)).ToList()
                                    If noIcon.Count > 0 Then Log.Write("Startup Manager: no icon for " & noIcon.Count & ":" & Environment.NewLine & "  " & String.Join(Environment.NewLine & "  ", noIcon.Take(100)))
                                End Sub, Lang.Tr("Reading startup programs, tasks and services..."))
        If Not ok Then Return
        _list.Items.Clear()
        _icons.Images.Clear()
        _icons.Images.Add("program", ProgramIcons.Placeholder(px))
        _icons.Images.Add("task", ProgramIcons.Placeholder(px, ChrW(&HE823)))
        _icons.Images.Add("service", ProgramIcons.Placeholder(px, ChrW(&HE912)))
        For Each kv In icons
            _icons.Images.Add("f:" & kv.Key, kv.Value)
            kv.Value.Dispose()                              ' the image list keeps its own copy
        Next
        _all = items
        Fill()
    End Sub

    Private Function IconKey(s As StartupItem) As String
        If s.ExePath <> "" AndAlso _icons.Images.ContainsKey("f:" & s.ExePath) Then Return "f:" & s.ExePath
        Select Case s.Kind
            Case StartupKind.Task : Return "task"
            Case StartupKind.Service : Return "service"
            Case Else : Return "program"
        End Select
    End Function

    Private Sub Fill()
        If _all Is Nothing Then Return
        _list.BeginUpdate()
        _list.Items.Clear()
        _list.Groups.Clear()
        Dim groups As New Dictionary(Of StartupKind, ListViewGroup) From {
            {StartupKind.Program, New ListViewGroup(Lang.Tr("Programs"))},
            {StartupKind.Task, New ListViewGroup(Lang.Tr("Scheduled tasks"))},
            {StartupKind.Service, New ListViewGroup(Lang.Tr("Services"))}}
        For Each g In groups.Values
            _list.Groups.Add(g)
        Next
        Dim shown = _all.Where(Function(x) Not (_hideMs.Checked AndAlso x.IsMicrosoft)).
                         OrderBy(Function(x) x.Kind).ThenBy(Function(x) x.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
        For Each s In shown
            Dim it As New ListViewItem(s.Name, groups(s.Kind)) With {.Tag = s, .ImageKey = IconKey(s)}
            it.SubItems.Add(s.Publisher)
            it.SubItems.Add("")
            it.SubItems.Add(Lang.Tr(s.Source))
            it.SubItems.Add(s.Command)
            ShowState(it)
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        Dim hidden As Integer = _all.Count - shown.Count
        Dim msg As String = Lang.Tr("{0} shown, {1} enabled.", shown.Count, shown.Where(Function(x) x.Enabled).Count())
        If hidden > 0 Then msg &= " " & Lang.Tr("{0} Microsoft entries hidden.", hidden)
        SetStatus(msg)
        UpdateButtons()
    End Sub

    Private Sub ShowState(it As ListViewItem)
        Dim s = DirectCast(it.Tag, StartupItem)
        If s.FileMissing Then
            it.SubItems(2).Text = Lang.Tr("File missing")
            it.ForeColor = UiTheme.Warn
            Return
        End If
        If s.Kind = StartupKind.Service Then
            Select Case s.StartType
                Case "auto" : it.SubItems(2).Text = Lang.Tr("Automatic")
                Case "delayed-auto" : it.SubItems(2).Text = Lang.Tr("Automatic (delayed)")
                Case "demand" : it.SubItems(2).Text = Lang.Tr("Manual")
                Case Else : it.SubItems(2).Text = Lang.Tr("Disabled")
            End Select
        Else
            it.SubItems(2).Text = If(s.Enabled, Lang.Tr("Enabled"), Lang.Tr("Disabled"))
        End If
        it.ForeColor = If(s.Enabled, UiTheme.Text, UiTheme.SubText)
    End Sub

    Private Sub Switch(enabled As Boolean)
        Dim rows = _list.SelectedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).ToList()
        If rows.Count = 0 Then Return
        If Not enabled AndAlso rows.Any(Function(r) DirectCast(r.Tag, StartupItem).IsMicrosoft AndAlso DirectCast(r.Tag, StartupItem).Kind <> StartupKind.Program) Then
            If Not Confirm(Lang.Tr("Some of these are parts of Windows. Disabling them can stop Windows features from working. Continue?"), True) Then Return
        End If
        Dim errors As New List(Of String)
        Dim changed As Integer = 0
        For Each it In rows
            Dim s = DirectCast(it.Tag, StartupItem)
            If s.Enabled = enabled Then Continue For
            Try
                StartupCore.SetEnabled(s, enabled)
                ShowState(it)
                changed += 1
            Catch ex As Exception
                errors.Add(s.Name & ": " & ex.Message)
                Log.Write("Could not switch " & s.Name, ex)
            End Try
        Next
        UpdateButtons()
        If errors.Count > 0 Then
            SetStatus(String.Join("  ", errors), UiTheme.Danger)
        ElseIf changed > 0 Then
            SetStatus(If(enabled, Lang.Tr("Enabled. It starts with Windows again from the next start."), Lang.Tr("Disabled. It no longer starts with Windows from the next start.")), UiTheme.Good)
        End If
    End Sub

    Private Sub DeleteSelected()
        Dim rows = _list.SelectedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing AndAlso DirectCast(i.Tag, StartupItem).Kind <> StartupKind.Service).ToList()
        If rows.Count = 0 Then Return
        Dim msg As String = Lang.Tr("Delete {0} startup entry(ies) for good? Disabling is safer and can be undone.", rows.Count)
        If rows.Any(Function(r) DirectCast(r.Tag, StartupItem).IsMicrosoft) Then msg &= Environment.NewLine & Environment.NewLine & Lang.Tr("Some of these are parts of Windows. Disabling them can stop Windows features from working. Continue?")
        If Not Confirm(msg, True) Then Return
        Dim errors As New List(Of String)
        For Each it In rows
            Dim s = DirectCast(it.Tag, StartupItem)
            Try
                StartupCore.Delete(s)
                _all.Remove(s)
                _list.Items.Remove(it)
            Catch ex As Exception
                errors.Add(s.Name & ": " & ex.Message)
            End Try
        Next
        If errors.Count > 0 Then SetStatus(String.Join("  ", errors), UiTheme.Danger)
        UpdateButtons()
    End Sub
End Class
