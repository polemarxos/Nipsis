Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Windows Repair: SFC, DISM and CHKDSK, plus the cleanup of old update files, with their output shown live.</summary>
Public Class RepairPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _output As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Both,
                                                  .Dock = DockStyle.Fill, .Font = New Font("Consolas", 9.0F), .WordWrap = False}
    Private ReadOnly _run As FlatButton
    Private _lastProgress As String = ""

    Public Sub New()
        MyBase.New(Lang.Tr("Windows Repair"), Lang.Tr("Windows' own check and repair tools. The usual repair is DISM RestoreHealth followed by SFC. Ticked items run one after the other."), ChrW(&HE90F))
        _run = AddButton(Lang.Tr("Run ticked"), ButtonKind.Primary, ChrW(&HE768), AddressOf RunTicked)
        AddSelectButtons(Function() _list)
        _list = MakeList("Check or repair|380", "Result|260", "Details|560")
        _list.CheckBoxes = True
        _list.ShowItemToolTips = True
        For Each t In RepairCore.Tasks()
            Dim desc As String = Lang.Tr(t.Description, t.DescriptionArg)
            Dim it As New ListViewItem(Lang.Tr(t.Name)) With {.Tag = t, .Checked = t.CheckedByDefault, .ToolTipText = desc}
            it.SubItems.Add("")
            it.SubItems.Add(desc)
            _list.Items.Add(it)
        Next
        AddHandler _list.ItemChecked, Sub() If Not IsBusy Then _run.Enabled = _list.CheckedItems.Count > 0

        Dim split As New SplitContainer With {.Dock = DockStyle.Fill, .Orientation = Orientation.Horizontal, .SplitterWidth = 8}
        split.Panel1.Controls.Add(Framed(_list))
        split.Panel2.Controls.Add(Framed(_output))
        split.Panel1.BackColor = Color.Transparent
        split.Panel2.BackColor = Color.Transparent
        AddHandler split.HandleCreated, Sub()
                                            Try
                                                split.SplitterDistance = CInt(split.Height * 0.42)
                                            Catch
                                            End Try
                                        End Sub
        Body.Controls.Add(split)
        SetStatus(Lang.Tr("Tick what to run and press Run ticked. You can keep using the PC meanwhile."))
    End Sub

    ''' <summary>Adds a line to the log; a progress line ("[=== 45.0% ===]", "Verification 45% complete") replaces the previous one.</summary>
    Private _running As ListViewItem
    Private _runningPct As Integer = -1

    Private Sub AppendOutput(line As String)
        If InvokeRequired Then
            BeginInvoke(Sub() AppendOutput(line))
            Return
        End If
        Dim isProgress As Boolean = line.Contains("%") AndAlso (line.Contains("[") OrElse line.Length < 80)
        If isProgress Then
            Dim pct = System.Text.RegularExpressions.Regex.Match(line, "(\d{1,3})[.,]?\d*\s*%")
            If pct.Success Then
                Dim n As Integer = Math.Min(100, CInt(pct.Groups(1).Value))
                SetProgress(n)
                If _running IsNot Nothing AndAlso n <> _runningPct Then
                    _runningPct = n
                    _running.SubItems(1).Text = Lang.Tr("Running... {0} %", n)
                    SetStatus(Lang.Tr("Running {0}... {1} %", Lang.Tr(DirectCast(_running.Tag, RepairTask).Name), n))
                End If
            End If
            If _lastProgress <> "" AndAlso _output.Text.EndsWith(_lastProgress & Environment.NewLine) Then
                _output.Text = _output.Text.Substring(0, _output.Text.Length - _lastProgress.Length - Environment.NewLine.Length)
            End If
            _lastProgress = line
        Else
            _lastProgress = ""
        End If
        _output.AppendText(line & Environment.NewLine)
    End Sub

    Private Async Sub RunTicked()
        Dim rows = _list.CheckedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).ToList()
        If rows.Count = 0 Then Return
        If rows.Any(Function(r) DirectCast(r.Tag, RepairTask).Id = "components_clean") AndAlso
           Not Confirm(Lang.Tr("Cleaning up old update files can take a while and cannot be undone. Installed updates stay installed. Continue?")) Then Return
        For Each r In rows
            r.SubItems(1).Text = Lang.Tr("Waiting")
            r.ForeColor = UiTheme.SubText
        Next
        _output.Clear()
        Dim results As New Dictionary(Of ListViewItem, Integer)
        Dim ok = Await RunAsync(Sub(ct)
                                    For Each r In rows
                                        Dim t = DirectCast(r.Tag, RepairTask)
                                        BeginInvoke(Sub()
                                                        r.SubItems(1).Text = Lang.Tr("Running...")
                                                        _running = r
                                                        _runningPct = -1
                                                        r.ForeColor = UiTheme.Accent
                                                    End Sub)
                                        SetStatus(Lang.Tr("Running {0}...", Lang.Tr(t.Name)))
                                        SetProgress(-1)
                                        AppendOutput("> " & IO.Path.GetFileName(t.Exe) & " " & t.Args)
                                        Dim code As Integer = RepairCore.Run(t.Exe, t.Args, AddressOf AppendOutput, ct)
                                        Log.Write("Repair " & t.Id & " -> exit code " & code)
                                        SyncLock results
                                            results(r) = code
                                        End SyncLock
                                        BeginInvoke(Sub()
                                                        _running = Nothing
                                                        ShowResult(r, code)
                                                    End Sub)
                                        AppendOutput("")
                                    Next
                                End Sub, Lang.Tr("Running..."))
        For Each r In rows
            If Not results.ContainsKey(r) Then
                r.SubItems(1).Text = If(ok, "", Lang.Tr("Not run"))
                r.ForeColor = UiTheme.Text
            End If
        Next
        If ok Then
            Dim bad As Integer = results.Where(Function(kv) Not IsGood(DirectCast(kv.Key.Tag, RepairTask).Id, kv.Value)).Count()
            If bad = 0 Then
                SetStatus(Lang.Tr("All finished. Read the log above for what was found."), UiTheme.Good)
            Else
                SetStatus(Lang.Tr("Finished; {0} item(s) need attention (see Result).", bad), UiTheme.Warn)
            End If
        End If
    End Sub

    Private Shared Function IsGood(id As String, code As Integer) As Boolean
        Return code = 0 OrElse (id = "chkdsk" AndAlso (code = 1 OrElse code = 2))
    End Function

    Private Sub ShowResult(r As ListViewItem, code As Integer)
        Dim t = DirectCast(r.Tag, RepairTask)
        r.SubItems(1).Text = Lang.Tr(RepairCore.DescribeExit(t.Id, code), code)
        r.ToolTipText = r.SubItems(1).Text
        r.ForeColor = If(IsGood(t.Id, code), UiTheme.Good, If(code = 3010, UiTheme.Warn, UiTheme.Danger))
    End Sub
End Class
