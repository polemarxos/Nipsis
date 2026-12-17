Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' The files one Disk Cleaner item found: name, size, date and folder, with a search box. Unticked files are kept
''' (left out of this clean). The list can be saved as a text file.
''' </summary>
Public Class CleanerFilesDialog
    Inherits Form

    Private Const MaxShown As Integer = 50000

    Private Class Row
        Public Path As String
        Public Size As Long
        Public Modified As DateTime
    End Class

    Private ReadOnly _scan As CleanScanResult
    Private ReadOnly _rows As New List(Of Row)
    Private ReadOnly _kept As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _list As ListView
    Private ReadOnly _search As New TextBox With {.Width = 260}
    Private ReadOnly _summary As Label
    Private _filling As Boolean

    ''' <summary>True when files were unticked (the scan result was changed).</summary>
    Public Property Changed As Boolean

    Public Sub New(title As String, scan As CleanScanResult)
        _scan = scan
        Text = Lang.Tr("Files of {0}", title)
        Icon = UiTheme.AppIcon(32)
        Font = UiTheme.BodyFont
        StartPosition = FormStartPosition.CenterParent
        ClientSize = New Size(980, 560)
        MinimumSize = New Size(640, 360)
        MinimizeBox = False
        BackColor = UiTheme.Back
        Padding = New Padding(14)

        For i As Integer = 0 To scan.Files.Count - 1
            Dim modified As DateTime = DateTime.MinValue
            Try
                modified = File.GetLastWriteTime(scan.Files(i))
            Catch
            End Try
            _rows.Add(New Row With {.Path = scan.Files(i), .Size = scan.Sizes(i), .Modified = modified})
        Next
        _rows.Sort(Function(a, b) b.Size.CompareTo(a.Size))      ' biggest first

        Dim top As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .WrapContents = True, .BackColor = Color.Transparent,
                                             .Padding = New Padding(0, 0, 0, 8)}
        Dim searchLbl = UiTheme.MakeLabel(Lang.Tr("Search:"))
        searchLbl.Margin = New Padding(0, 8, 6, 0)
        _search.Margin = New Padding(0, 4, 14, 0)
        top.Controls.Add(searchLbl)
        top.Controls.Add(_search)
        Dim tickAll As New FlatButton(Lang.Tr("Select all"), ButtonKind.Neutral, ChrW(&HE8B3)) With {.Margin = New Padding(0, 0, 8, 0)}
        Dim tickNone As New FlatButton(Lang.Tr("Select none"), ButtonKind.Neutral, ChrW(&HE711)) With {.Margin = New Padding(0, 0, 8, 0)}
        Dim openBtn As New FlatButton(Lang.Tr("Open folder"), ButtonKind.Neutral, ChrW(&HE838)) With {.Margin = New Padding(0, 0, 8, 0)}
        Dim saveBtn As New FlatButton(Lang.Tr("Save list..."), ButtonKind.Neutral, ChrW(&HE74E)) With {.Margin = New Padding(0, 0, 8, 0)}
        AddHandler tickAll.Click, Sub() TickShown(True)
        AddHandler tickNone.Click, Sub() TickShown(False)
        AddHandler openBtn.Click, Sub() OpenSelected()
        AddHandler saveBtn.Click, Sub() SaveList()
        top.Controls.AddRange({tickAll, tickNone, openBtn, saveBtn})

        _list = ToolPage.MakeList("File|260", "Size|90|r", "Modified|140", "Folder|440")
        _list.CheckBoxes = True
        _list.ShowItemToolTips = True
        AddHandler _list.ItemChecked, AddressOf OnChecked
        AddHandler _list.DoubleClick, Sub() OpenSelected()

        _summary = UiTheme.MakeLabel("", True)
        _summary.Dock = DockStyle.Bottom
        _summary.AutoSize = False
        _summary.Height = 30
        _summary.TextAlign = ContentAlignment.MiddleLeft

        Dim buttons As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .FlowDirection = FlowDirection.RightToLeft, .AutoSize = True,
                                                 .Padding = New Padding(0, 8, 0, 0), .BackColor = Color.Transparent}
        Dim ok As New FlatButton(Lang.Tr("OK"), ButtonKind.Primary)
        Dim cancel As New FlatButton(Lang.Tr("Cancel"), ButtonKind.Neutral) With {.Margin = New Padding(0, 0, 8, 0)}
        AddHandler ok.Click, Sub() Accept()
        AddHandler cancel.Click, Sub()
                                     DialogResult = DialogResult.Cancel
                                     Close()
                                 End Sub
        buttons.Controls.Add(ok)
        buttons.Controls.Add(cancel)

        Controls.Add(ToolPage.Framed(_list))
        Controls.Add(top)
        Controls.Add(_summary)
        Controls.Add(buttons)

        Dim timer As New Timer With {.Interval = 250}
        AddHandler timer.Tick, Sub()
                                   timer.Stop()
                                   Fill()
                               End Sub
        AddHandler _search.TextChanged, Sub()
                                            timer.Stop()
                                            timer.Start()
                                        End Sub
        UiTheme.Apply(Me)
        Fill()
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UiTheme.ApplyTitleBar(Me)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        DialogLayout.ScaleForDpi(Me)
        MyBase.OnLoad(e)
    End Sub

    Private Function ShownRows() As IEnumerable(Of Row)
        Dim q As String = _search.Text.Trim()
        If q = "" Then Return _rows
        Return _rows.Where(Function(r) r.Path.Contains(q, StringComparison.OrdinalIgnoreCase))
    End Function

    Private Sub Fill()
        _filling = True
        _list.BeginUpdate()
        _list.Items.Clear()
        Dim items As New List(Of ListViewItem)
        For Each r In ShownRows().Take(MaxShown)
            Dim it As New ListViewItem(Path.GetFileName(r.Path)) With {.Tag = r, .Checked = Not _kept.Contains(r.Path), .ToolTipText = r.Path}
            it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = Fmt.Bytes(r.Size), .Tag = r.Size})
            it.SubItems.Add(New ListViewItem.ListViewSubItem With {.Text = If(r.Modified = DateTime.MinValue, "", r.Modified.ToString("g")), .Tag = r.Modified.Ticks})
            it.SubItems.Add(Path.GetDirectoryName(r.Path))
            items.Add(it)
        Next
        _list.Items.AddRange(items.ToArray())
        _list.EndUpdate()
        _filling = False
        UpdateSummary()
    End Sub

    Private Sub OnChecked(sender As Object, e As ItemCheckedEventArgs)
        If _filling OrElse e.Item Is Nothing Then Return
        Dim r = DirectCast(e.Item.Tag, Row)
        If e.Item.Checked Then _kept.Remove(r.Path) Else _kept.Add(r.Path)
        UpdateSummary()
    End Sub

    Private Sub TickShown(state As Boolean)
        For Each r In ShownRows()
            If state Then _kept.Remove(r.Path) Else _kept.Add(r.Path)
        Next
        Fill()
    End Sub

    Private Sub UpdateSummary()
        Dim del = _rows.Where(Function(r) Not _kept.Contains(r.Path)).ToList()
        Dim text As String = Lang.Tr("{0} of {1} files will be deleted ({2}).", Fmt.Number(del.Count), Fmt.Number(_rows.Count), Fmt.Bytes(del.Sum(Function(r) r.Size)))
        If _kept.Count > 0 Then text &= "  " & Lang.Tr("Unticked files are kept.")
        Dim shownCount As Integer = ShownRows().Count()
        If shownCount > MaxShown Then text &= "  " & Lang.Tr("Only the first {0} are listed; use Search to find others.", Fmt.Number(MaxShown))
        _summary.Text = text
    End Sub

    Private Sub OpenSelected()
        If _list.SelectedItems.Count = 0 Then Return
        Dim p As String = DirectCast(_list.SelectedItems(0).Tag, Row).Path
        Try
            Dim explorer As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")
            If File.Exists(p) Then
                Process.Start(New ProcessStartInfo(explorer, "/select,""" & p & """") With {.UseShellExecute = False})
            ElseIf Directory.Exists(Path.GetDirectoryName(p)) Then
                Process.Start(New ProcessStartInfo(explorer, """" & Path.GetDirectoryName(p) & """") With {.UseShellExecute = False})
            End If
        Catch ex As Exception
            Log.Write("Could not open the folder of " & p, ex)
        End Try
    End Sub

    ''' <summary>Saves the list (tab-separated: path, size in bytes, modified, kept or deleted) for Excel or Notepad.</summary>
    Private Sub SaveList()
        Using d As New SaveFileDialog With {.Title = Lang.Tr("Save list..."), .Filter = Lang.Tr("Text file") & " (*.txt)|*.txt|CSV (*.csv)|*.csv",
                                            .FileName = "Nipsis-files-" & DateTime.Now.ToString("yyyy-MM-dd") & ".txt"}
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim csv As Boolean = d.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
            Dim sep As String = If(csv, ";", vbTab)
            Dim quote = Function(v As String) If(csv, """" & v.Replace("""", """""") & """", v)
            Dim lines As New List(Of String) From {String.Join(sep, {"Path", "Size", "Modified", "Action"})}
            For Each r In _rows
                lines.Add(String.Join(sep, {quote(r.Path), r.Size.ToString(), If(r.Modified = DateTime.MinValue, "", r.Modified.ToString("yyyy-MM-dd HH:mm")),
                                           If(_kept.Contains(r.Path), "keep", "delete")}))
            Next
            Try
                File.WriteAllLines(d.FileName, lines, New System.Text.UTF8Encoding(True))
            Catch ex As Exception
                MessageBox.Show(Me, ex.Message, "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
        End Using
    End Sub

    Private Sub Accept()
        If _kept.Count > 0 Then
            For i As Integer = _scan.Files.Count - 1 To 0 Step -1
                If _kept.Contains(_scan.Files(i)) Then
                    _scan.Bytes -= _scan.Sizes(i)
                    _scan.Files.RemoveAt(i)
                    _scan.Sizes.RemoveAt(i)
                End If
            Next
            Changed = True
        End If
        DialogResult = DialogResult.OK
        Close()
    End Sub
End Class
