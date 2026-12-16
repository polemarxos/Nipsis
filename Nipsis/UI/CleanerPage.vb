Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Disk Cleaner: temporary files, caches, error reports and the Recycle Bin.</summary>
Public Class CleanerPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _targets As List(Of CleanTarget) = CleanerCore.DefaultTargets()
    Private ReadOnly _scans As New Dictionary(Of String, CleanScanResult)
    Private ReadOnly _clean As FlatButton
    Private _filling As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Disk Cleaner"), Lang.Tr("Frees space by removing temporary files, caches and old reports. Your documents, passwords and browser history are never touched."), ChrW(&HE74D))
        AddButton(Lang.Tr("Analyze"), ButtonKind.Neutral, ChrW(&HE721), AddressOf Analyze)
        _clean = AddButton(Lang.Tr("Clean"), ButtonKind.Primary, ChrW(&HE74D), AddressOf Clean)
        _clean.Enabled = False

        _list = MakeList("Item|260", "Size|110|r", "Details|520")
        _list.CheckBoxes = True
        _list.ShowItemToolTips = True
        Dim groups As New Dictionary(Of String, ListViewGroup)
        For Each g In {"Windows", "Browsers"}
            Dim lg As New ListViewGroup(g, Lang.Tr(g))
            _list.Groups.Add(lg)
            groups(g) = lg
        Next
        _filling = True
        Dim s = AppSettings.Current
        For Each t In _targets
            Dim it As New ListViewItem(Lang.Tr(t.Name), groups(t.Group)) With {.Tag = t, .ToolTipText = Lang.Tr(t.Description)}
            it.SubItems.Add("")
            it.SubItems.Add(Lang.Tr(t.Description))
            it.Checked = If(s.CleanerUnchecked.Contains(t.Id), False, If(s.CleanerUnchecked.Contains("+" & t.Id), True, t.CheckedByDefault))
            _list.Items.Add(it)
        Next
        _filling = False
        AddHandler _list.ItemChecked, AddressOf OnChecked
        Body.Controls.Add(Framed(_list))
        SetStatus(Lang.Tr("Press Analyze to see how much space can be freed."))
    End Sub

    ''' <summary>Remembers which items are ticked (only the ones that differ from the default).</summary>
    Private Sub OnChecked(sender As Object, e As ItemCheckedEventArgs)
        If _filling Then Return
        Dim s = AppSettings.Current
        s.CleanerUnchecked.Clear()
        For Each it As ListViewItem In _list.Items
            Dim t = DirectCast(it.Tag, CleanTarget)
            If it.Checked <> t.CheckedByDefault Then s.CleanerUnchecked.Add(If(it.Checked, "+" & t.Id, t.Id))
        Next
        s.Save()
        UpdateTotal()
    End Sub

    Private Sub UpdateTotal()
        If _scans.Count = 0 Then Return
        Dim total As Long = 0
        For Each it As ListViewItem In _list.Items
            Dim r As CleanScanResult = Nothing
            If it.Checked AndAlso _scans.TryGetValue(DirectCast(it.Tag, CleanTarget).Id, r) Then total += r.Bytes
        Next
        _clean.Enabled = total > 0
        SetStatus(Lang.Tr("{0} can be freed from the ticked items.", Fmt.Bytes(total)), UiTheme.Accent)
    End Sub

    Private Async Sub Analyze()
        _scans.Clear()
        Dim checkedTargets = _list.Items.Cast(Of ListViewItem)().Select(Function(i) DirectCast(i.Tag, CleanTarget)).ToList()
        Dim ok = Await RunAsync(Sub(ct)
                                    For Each t In checkedTargets
                                        SetStatus(Lang.Tr("Checking {0}...", Lang.Tr(t.Name)))
                                        Dim r = CleanerCore.Scan(t, ct)
                                        SyncLock _scans
                                            _scans(t.Id) = r
                                        End SyncLock
                                    Next
                                End Sub, Lang.Tr("Analyzing..."))
        For Each it As ListViewItem In _list.Items
            Dim t = DirectCast(it.Tag, CleanTarget)
            Dim r As CleanScanResult = Nothing
            If _scans.TryGetValue(t.Id, r) Then
                If r.SkipReason <> "" Then
                    it.SubItems(1).Text = "-"
                    it.SubItems(2).Text = r.SkipReason
                    it.ForeColor = UiTheme.Warn
                Else
                    it.SubItems(1).Text = Fmt.Bytes(r.Bytes)
                    it.SubItems(2).Text = If(t.IsRecycleBin, Lang.Tr(t.Description), Lang.Tr("{0} files", r.Files.Count.ToString("N0")))
                    it.ForeColor = If(r.Bytes > 0, UiTheme.Text, UiTheme.SubText)
                End If
            End If
        Next
        If ok Then UpdateTotal()
    End Sub

    Private Async Sub Clean()
        Dim chosen As New List(Of CleanScanResult)
        For Each it As ListViewItem In _list.Items
            Dim r As CleanScanResult = Nothing
            If it.Checked AndAlso _scans.TryGetValue(DirectCast(it.Tag, CleanTarget).Id, r) AndAlso r.Bytes > 0 Then chosen.Add(r)
        Next
        If chosen.Count = 0 Then Return
        Dim total As Long = chosen.Sum(Function(r) r.Bytes)
        If Not Confirm(Lang.Tr("Delete {0} of temporary files from {1} item(s)?", Fmt.Bytes(total), chosen.Count)) Then Return
        Dim freed As Long = 0, failed As Integer = 0
        Dim ok = Await RunAsync(Sub(ct)
                                    For Each r In chosen
                                        SetStatus(Lang.Tr("Cleaning {0}...", Lang.Tr(r.Target.Name)))
                                        Dim res = CleanerCore.Clean(r, ct)
                                        freed += res.FreedBytes
                                        failed += res.Failed
                                    Next
                                End Sub, Lang.Tr("Cleaning..."))
        Log.Write("Disk Cleaner freed " & freed & " bytes (" & failed & " files in use)")
        _scans.Clear()
        _clean.Enabled = False
        For Each it As ListViewItem In _list.Items
            it.SubItems(1).Text = ""
            it.SubItems(2).Text = Lang.Tr(DirectCast(it.Tag, CleanTarget).Description)
            it.ForeColor = UiTheme.Text
        Next
        If ok Then
            Dim msg As String = Lang.Tr("Done: {0} freed.", Fmt.Bytes(freed))
            If failed > 0 Then msg &= " " & Lang.Tr("{0} files were in use and were left alone.", failed)
            SetStatus(msg, UiTheme.Good)
        End If
    End Sub
End Class
