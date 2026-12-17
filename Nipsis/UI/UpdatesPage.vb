Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Software Update: newer versions of installed programs, through winget.</summary>
Public Class UpdatesPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _output As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical,
                                                  .Dock = DockStyle.Fill, .Font = New Font("Consolas", 9.0F), .WordWrap = False}
    Private ReadOnly _updateSel As FlatButton
    Private ReadOnly _updateAll As FlatButton
    Private _checked As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Software Update"), Lang.Tr("Checks your programs for newer versions with winget, Windows' own package manager, and installs them quietly."), ChrW(&HE895))
        AddButton(Lang.Tr("Check for updates"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf CheckUpdates)
        _updateSel = AddButton(Lang.Tr("Update ticked"), ButtonKind.Primary, ChrW(&HE896), AddressOf UpdateTicked)
        _updateAll = AddButton(Lang.Tr("Update all"), ButtonKind.Neutral, ChrW(&HE896), AddressOf UpdateAll)
        _updateSel.Enabled = False
        _updateAll.Enabled = False
        AddSelectButtons(Function() _list)

        _list = MakeList("Program|260", "Id|230", "Installed|120", "Available|120", "Source|90")
        _list.CheckBoxes = True
        _list.ShowItemToolTips = True
        AddHandler _list.ItemChecked, Sub() _updateSel.Enabled = _list.CheckedItems.Count > 0 AndAlso Not IsBusy

        Dim split As New SplitContainer With {.Dock = DockStyle.Fill, .Orientation = Orientation.Horizontal, .SplitterWidth = 8}
        split.Panel1.Controls.Add(Framed(_list))
        split.Panel2.Controls.Add(Framed(_output))
        split.Panel1.BackColor = Color.Transparent
        split.Panel2.BackColor = Color.Transparent
        AddHandler split.HandleCreated, Sub()
                                            Try
                                                split.SplitterDistance = CInt(split.Height * 0.68)
                                            Catch
                                            End Try
                                        End Sub
        Body.Controls.Add(split)
    End Sub

    Public Overrides Sub OnShown()
        If Not _checked Then CheckUpdates()
    End Sub

    Private Sub AppendOutput(line As String)
        If InvokeRequired Then
            BeginInvoke(Sub() AppendOutput(line))
            Return
        End If
        ' winget's progress bars are redrawn with \r and block characters; keep the log readable
        Dim t As String = line.Replace(vbCr, "").Trim()
        If t = "" OrElse t.All(Function(c) "-\|/█▒ ".Contains(c)) Then Return
        _output.AppendText(t & Environment.NewLine)
    End Sub

    Private Async Sub CheckUpdates()
        _checked = True
        Dim found As List(Of WingetUpdate) = Nothing
        _output.Clear()
        Dim ok = Await RunAsync(Sub(ct)
                                    SetProgress(-1)
                                    found = WingetCore.ListUpdatesAsync(ct).GetAwaiter().GetResult()
                                End Sub, Lang.Tr("Asking winget for updates (this can take a minute)..."))
        If Not ok Then Return
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each u In found
            Dim it As New ListViewItem(u.Name) With {.Tag = u, .Checked = Not u.IdTruncated}
            it.SubItems.Add(u.Id)
            it.SubItems.Add(u.Version)
            it.SubItems.Add(u.Available)
            it.SubItems.Add(u.Source)
            If u.IdTruncated Then
                it.ForeColor = UiTheme.SubText
                it.ToolTipText = Lang.Tr("This one can only be updated with Update all.")
            End If
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        _updateAll.Enabled = found.Count > 0
        _updateSel.Enabled = _list.CheckedItems.Count > 0
        If found.Count = 0 Then
            SetStatus(Lang.Tr("All programs winget knows about are up to date."), UiTheme.Good)
        Else
            SetStatus(Lang.Tr("{0} update(s) available.", found.Count), UiTheme.Accent)
        End If
    End Sub

    Private Async Sub UpdateTicked()
        Dim ids = _list.CheckedItems.Cast(Of ListViewItem)().Select(Function(i) DirectCast(i.Tag, WingetUpdate)).
                        Where(Function(u) Not u.IdTruncated).ToList()
        If ids.Count = 0 Then Return
        If Not Confirm(Lang.Tr("Install {0} update(s)? Close the programs being updated first.", ids.Count)) Then Return
        Dim failed As New List(Of String)
        _output.Clear()
        Dim ok = Await RunAsync(Sub(ct)
                                    Dim n As Integer = 0
                                    For Each u In ids
                                        n += 1
                                        SetStatus(Lang.Tr("Updating {0} ({1} of {2})...", u.Name, n, ids.Count))
                                        SetProgress((n - 1) * 100 \ ids.Count)
                                        AppendOutput("> " & u.Name)
                                        Dim r = WingetCore.RunAsync(WingetCore.UpgradeArgs(u.Id), AddressOf AppendOutput, ct).GetAwaiter().GetResult()
                                        If r.ExitCode <> 0 Then failed.Add(u.Name)
                                        Log.Write("winget upgrade " & u.Id & " -> exit code " & r.ExitCode)
                                    Next
                                End Sub, Lang.Tr("Installing updates..."))
        If ok Then
            If failed.Count = 0 Then
                SetStatus(Lang.Tr("All updates were installed."), UiTheme.Good)
            Else
                SetStatus(Lang.Tr("These could not be updated: {0}", String.Join(", ", failed)), UiTheme.Warn)
            End If
            CheckUpdatesQuiet()
        End If
    End Sub

    Private Async Sub UpdateAll()
        If Not Confirm(Lang.Tr("Install every available update? Close your other programs first.")) Then Return
        _output.Clear()
        Dim code As Integer = 0
        Dim ok = Await RunAsync(Sub(ct)
                                    Dim r = WingetCore.RunAsync(WingetCore.UpgradeAllArgs(), AddressOf AppendOutput, ct).GetAwaiter().GetResult()
                                    code = r.ExitCode
                                    Log.Write("winget upgrade --all -> exit code " & r.ExitCode)
                                End Sub, Lang.Tr("Installing all updates..."))
        If ok Then
            SetStatus(If(code = 0, Lang.Tr("All updates were installed."), Lang.Tr("Some updates could not be installed; see the log below.")), If(code = 0, UiTheme.Good, UiTheme.Warn))
            CheckUpdatesQuiet()
        End If
    End Sub

    ''' <summary>Refreshes the list after installing, keeping the status message.</summary>
    Private Async Sub CheckUpdatesQuiet()
        Dim found As List(Of WingetUpdate) = Nothing
        Try
            found = Await WingetCore.ListUpdatesAsync()
        Catch
            Return
        End Try
        Dim ids = New HashSet(Of String)(found.Select(Function(u) u.Id), StringComparer.OrdinalIgnoreCase)
        For Each it In _list.Items.Cast(Of ListViewItem)().ToList()
            If Not ids.Contains(DirectCast(it.Tag, WingetUpdate).Id) Then _list.Items.Remove(it)
        Next
        _updateAll.Enabled = _list.Items.Count > 0
        _updateSel.Enabled = _list.CheckedItems.Count > 0
    End Sub
End Class
