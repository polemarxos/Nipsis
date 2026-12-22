Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>
''' Base of every tool page: a title, a short description, a toolbar, the content and a status line with progress.
''' Long jobs go through RunAsync, which runs them off the UI thread, shows progress and can be cancelled.
''' </summary>
Public Class ToolPage
    Inherits UserControl

    Public ReadOnly Property Title As String
    Public ReadOnly Property Glyph As String
    Protected ReadOnly Toolbar As New FlowLayoutPanel With {.Dock = DockStyle.Top, .AutoSize = True, .WrapContents = True,
                                                           .Padding = New Padding(0, 4, 0, 10), .BackColor = Color.Transparent}
    Protected ReadOnly Body As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}
    Private ReadOnly _status As Label
    Private ReadOnly _progress As New ProgressBar With {.Width = 180, .Height = 8, .Visible = False, .Style = ProgressBarStyle.Continuous}
    Private ReadOnly _cancel As FlatButton
    Private _cts As CancellationTokenSource
    Private ReadOnly _busyControls As New List(Of Control)

    Public ReadOnly Property IsBusy As Boolean
        Get
            Return _cts IsNot Nothing
        End Get
    End Property

    Public Sub New(title As String, description As String, glyph As String)
        Me.Title = title
        Me.Glyph = glyph
        Dock = DockStyle.Fill
        Padding = New Padding(28, 22, 28, 14)
        Font = UiTheme.BodyFont

        Dim header As New Panel With {.Dock = DockStyle.Top, .Height = 74, .BackColor = Color.Transparent}
        Dim t = UiTheme.MakeLabel(title, False, UiTheme.TitleFont)
        t.Location = New Point(0, 0)
        Dim d = UiTheme.MakeLabel(description, True)
        d.AutoSize = False
        d.Location = New Point(2, 40)
        d.Height = 32
        d.Width = 900
        d.Anchor = AnchorStyles.Left Or AnchorStyles.Top Or AnchorStyles.Right
        header.Controls.Add(t)
        header.Controls.Add(d)
        AddHandler header.Resize, Sub() d.Width = Math.Max(200, header.Width - 4)

        Dim footer As New Panel With {.Dock = DockStyle.Bottom, .Height = 40, .BackColor = Color.Transparent}
        _status = UiTheme.MakeLabel("", True)
        _status.AutoSize = False
        _status.AutoEllipsis = True
        _status.Dock = DockStyle.Fill
        _status.TextAlign = ContentAlignment.MiddleLeft
        _cancel = New FlatButton(Lang.Tr("Stop"), ButtonKind.Neutral) With {.Visible = False, .Dock = DockStyle.Right, .Height = 30}
        AddHandler _cancel.Click, Sub() _cts?.Cancel()
        Dim progHost As New Panel With {.Dock = DockStyle.Right, .Width = 200, .BackColor = Color.Transparent}
        _progress.Location = New Point(10, 16)
        progHost.Controls.Add(_progress)
        footer.Controls.Add(_status)
        footer.Controls.Add(progHost)
        footer.Controls.Add(_cancel)

        Controls.Add(Body)
        Controls.Add(footer)
        Controls.Add(Toolbar)
        Controls.Add(header)
    End Sub

    ''' <summary>Adds a toolbar button. disableWhileBusy: greyed out while a job runs.</summary>
    Protected Function AddButton(text As String, kind As ButtonKind, glyph As String, onClick As Action, Optional disableWhileBusy As Boolean = True) As FlatButton
        Dim b As New FlatButton(text, kind, glyph) With {.Margin = New Padding(0, 0, 8, 0)}
        AddHandler b.Click, Sub()
                                If b.Enabled Then onClick()
                            End Sub
        Toolbar.Controls.Add(b)
        If disableWhileBusy Then _busyControls.Add(b)
        Return b
    End Function

    ''' <summary>
    ''' "Select all" and "Select none" buttons for a list: lists with tick boxes are ticked/unticked, other lists get
    ''' their rows selected. selectAll can replace what "Select all" does (e.g. duplicates keep one copy unticked).
    ''' </summary>
    Protected Sub AddSelectButtons(getList As Func(Of ListView), Optional selectAll As Action = Nothing)
        AddButton(Lang.Tr("Select all"), ButtonKind.Neutral, ChrW(&HE8B3), Sub()
                                                                            If selectAll IsNot Nothing Then
                                                                                selectAll()
                                                                            Else
                                                                                SetAll(getList(), True)
                                                                            End If
                                                                        End Sub)
        AddButton(Lang.Tr("Select none"), ButtonKind.Neutral, ChrW(&HE711), Sub() SetAll(getList(), False))
    End Sub

    ''' <summary>Ticks/unticks (or selects/deselects) every row in one go.</summary>
    Protected Sub SetAll(lv As ListView, value As Boolean)
        If lv Is Nothing Then Return
        OnBulkCheckStart()
        lv.BeginUpdate()
        Try
            For Each it As ListViewItem In lv.Items
                If it Is Nothing Then Continue For
                If lv.CheckBoxes Then it.Checked = value Else it.Selected = value
            Next
        Finally
            lv.EndUpdate()
            OnBulkCheckEnd()
        End Try
        If Not lv.CheckBoxes AndAlso value Then lv.Focus()
    End Sub

    ''' <summary>Called before many rows are ticked at once (pages skip per-row work then).</summary>
    Protected Overridable Sub OnBulkCheckStart()
    End Sub

    ''' <summary>Called after many rows were ticked at once.</summary>
    Protected Overridable Sub OnBulkCheckEnd()
    End Sub

    ''' <summary>Other controls to grey out while a job runs.</summary>
    Protected Sub DisableWhileBusy(ParamArray cs As Control())
        _busyControls.AddRange(cs)
    End Sub

    Protected Sub SetStatus(text As String, Optional color As Color = Nothing)
        If InvokeRequired Then
            BeginInvoke(Sub() SetStatus(text, color))
            Return
        End If
        _status.Text = text
        _status.ForeColor = If(color = Nothing, UiTheme.SubText, color)
    End Sub

    ''' <summary>-1 = moving bar (unknown length), 0-100 = percent.</summary>
    Protected Sub SetProgress(percent As Integer)
        If InvokeRequired Then
            BeginInvoke(Sub() SetProgress(percent))
            Return
        End If
        If percent < 0 Then
            _progress.Style = ProgressBarStyle.Marquee
        Else
            _progress.Style = ProgressBarStyle.Continuous
            _progress.Value = Math.Clamp(percent, 0, 100)
        End If
    End Sub

    ''' <summary>Runs a job on a worker thread with progress, Stop button and error handling. Returns False on error/cancel.</summary>
    Protected Async Function RunAsync(work As Action(Of CancellationToken), Optional startText As String = "") As Task(Of Boolean)
        If _cts IsNot Nothing Then Return False
        _cts = New CancellationTokenSource()
        ' remember which controls were enabled, so a button that was greyed out (nothing to clean, nothing ticked...)
        ' stays greyed out afterwards
        Dim before As New Dictionary(Of Control, Boolean)
        For Each c In _busyControls
            before(c) = c.Enabled
            c.Enabled = False
        Next
        _progress.Style = ProgressBarStyle.Marquee
        _progress.Visible = True
        _cancel.Visible = True
        If startText <> "" Then SetStatus(startText)
        Dim ok As Boolean = False
        Dim writtenBefore As Long = ProcessIo.BytesWritten()
        Try
            Dim token = _cts.Token
            Await Task.Run(Sub() work(token), token)
            ok = True
        Catch ex As OperationCanceledException
            SetStatus(Lang.Tr("Stopped."))
        Catch ex As Exception
            Log.Write("Error in " & Title, ex)
            SetStatus(ex.Message, UiTheme.Danger)
            MessageBox.Show(FindForm(), ex.Message, "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            ' how much each job wrote, so heavy writing can be traced to the tool that did it
            Dim wrote As Long = ProcessIo.BytesWritten() - writtenBefore
            If wrote >= 5L * 1024 * 1024 Then Log.Write(Title & " (" & startText & "): wrote " & Fmt.Bytes(wrote))
            _cts.Dispose()
            _cts = Nothing
            _progress.Visible = False
            _cancel.Visible = False
            For Each c In _busyControls
                Dim was As Boolean = True
                If before.TryGetValue(c, was) Then c.Enabled = was Else c.Enabled = True
            Next
        End Try
        Return ok
    End Function

    ''' <summary>Called when the page is shown (e.g. to load its list the first time).</summary>
    Public Overridable Sub OnShown()
    End Sub

    ' ---------- helpers for the pages ----------

    Public Shared Function MakeList(ParamArray columns As String()) As ListView
        Dim lv As New DoubleBufferedListView With {.View = View.Details, .FullRowSelect = True, .Dock = DockStyle.Fill,
                                                   .HideSelection = False, .Font = UiTheme.BodyFont}
        For Each c In columns
            Dim parts = c.Split("|"c)
            Dim w As Integer = If(parts.Length > 1, CInt(parts(1)), 160)
            Dim h = lv.Columns.Add(Lang.Tr(parts(0)), w)
            If parts.Length > 2 AndAlso parts(2) = "r" Then h.TextAlign = HorizontalAlignment.Right
        Next
        Return lv
    End Function

    ''' <summary>A thin bordered box around a control (lists look flat without one).</summary>
    Public Shared Function Framed(c As Control) As Panel
        Dim p As New BorderPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(1)}
        c.Dock = DockStyle.Fill
        p.Controls.Add(c)
        Return p
    End Function

    Protected Sub OpenInExplorer(path As String)
        Try
            If File.Exists(path) Then
                Process.Start(New ProcessStartInfo(IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,""" & path & """") With {.UseShellExecute = False})
            ElseIf Directory.Exists(path) Then
                Process.Start(New ProcessStartInfo(IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), """" & path & """") With {.UseShellExecute = False})
            ElseIf Directory.Exists(IO.Path.GetDirectoryName(path)) Then
                OpenInExplorer(IO.Path.GetDirectoryName(path))
            End If
        Catch ex As Exception
            SetStatus(ex.Message, UiTheme.Danger)
        End Try
    End Sub

    Protected Function Confirm(text As String, Optional danger As Boolean = False) As Boolean
        Return MessageBox.Show(FindForm(), text, "Nipsis", MessageBoxButtons.YesNo,
                               If(danger, MessageBoxIcon.Warning, MessageBoxIcon.Question), MessageBoxDefaultButton.Button2) = DialogResult.Yes
    End Function

    ''' <summary>Sends a file or folder to the Recycle Bin (so a mistake can be undone).</summary>
    Protected Shared Sub Recycle(path As String)
        If Directory.Exists(path) Then
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
        Else
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
        End If
    End Sub
End Class

''' <summary>A ListView that does not flicker and draws its column headers in the theme's colours.</summary>
Public Class DoubleBufferedListView
    Inherits ListView
    Public Sub New()
        DoubleBuffered = True
        OwnerDraw = True
    End Sub
    ' ---------- group titles ("Programs", "Browsers"...) ----------
    ' Windows draws them in dark blue, unreadable on the dark background, and WinForms has no event for them,
    ' so the list's own custom-draw message is caught here and the title is drawn in the theme's colours.

    <StructLayout(LayoutKind.Sequential)>
    Private Structure RECT
        Public Left, Top, Right, Bottom As Integer
    End Structure

    ' NMHDR is its own structure: on 64-bit Windows it is padded to 24 bytes, so the fields after it start at 24
    <StructLayout(LayoutKind.Sequential)>
    Private Structure NMHDR
        Public hwndFrom As IntPtr
        Public idFrom As IntPtr
        Public code As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NMCUSTOMDRAW
        Public hdr As NMHDR
        Public dwDrawStage As Integer
        Public hdc As IntPtr
        Public rc As RECT
        Public dwItemSpec As IntPtr
        Public uItemState As Integer
        Public lItemlParam As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NMLVCUSTOMDRAW
        Public nmcd As NMCUSTOMDRAW
        Public clrText As Integer
        Public clrTextBk As Integer
        Public iSubItem As Integer
        Public dwItemType As Integer
    End Structure

    <DllImport("user32.dll")>
    Private Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As RECT) As IntPtr
    End Function

    Private Const WM_REFLECT_NOTIFY As Integer = &H204E
    Private Const NM_CUSTOMDRAW As Integer = -12
    Private Const CDDS_PREPAINT As Integer = 1
    Private Const LVCDI_GROUP As Integer = 1
    Private Const CDRF_SKIPDEFAULT As Integer = 4
    Private Const LVM_GETGROUPRECT As Integer = &H1062
    Private Const LVGGR_HEADER As Integer = 1
    Private Shared ReadOnly GroupIdProperty As Reflection.PropertyInfo =
        GetType(ListViewGroup).GetProperty("ID", Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Public)
    Private Shared _groupDrawFailed As Boolean
    Private Shared ReadOnly GroupFont As New Font("Segoe UI Semibold", 9.75F)

    Protected Overrides Sub WndProc(ByRef m As Message)
        If m.Msg = WM_REFLECT_NOTIFY AndAlso ShowGroups AndAlso Groups.Count > 0 AndAlso Not _groupDrawFailed AndAlso GroupIdProperty IsNot Nothing Then
            Try
                Dim code As Integer = Marshal.ReadInt32(m.LParam, IntPtr.Size * 2)
                If code = NM_CUSTOMDRAW Then
                    Dim cd = Marshal.PtrToStructure(Of NMLVCUSTOMDRAW)(m.LParam)
                    If cd.dwItemType = LVCDI_GROUP AndAlso cd.nmcd.dwDrawStage = CDDS_PREPAINT Then
                        If DrawGroupTitle(cd.nmcd.hdc, CInt(cd.nmcd.dwItemSpec)) Then
                            m.Result = New IntPtr(CDRF_SKIPDEFAULT)
                            Return
                        End If
                    End If
                End If
            Catch ex As Exception
                _groupDrawFailed = True                    ' never again: Windows then draws the titles itself
                Log.Write("Drawing list group titles failed", ex)
            End Try
        End If
        MyBase.WndProc(m)
    End Sub

    Private Function DrawGroupTitle(hdc As IntPtr, groupId As Integer) As Boolean
        Dim group As ListViewGroup = Nothing
        For Each g As ListViewGroup In Groups
            If CInt(GroupIdProperty.GetValue(g)) = groupId Then
                group = g
                Exit For
            End If
        Next
        If group Is Nothing OrElse hdc = IntPtr.Zero Then Return False
        Dim rc As New RECT With {.Top = LVGGR_HEADER}
        If SendMessage(Handle, LVM_GETGROUPRECT, New IntPtr(groupId), rc) = IntPtr.Zero Then Return False
        Dim r As New Rectangle(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top)
        If r.Width <= 0 OrElse r.Height <= 0 Then Return False
        Using g = Graphics.FromHdc(hdc)
            Using b As New SolidBrush(UiTheme.Surface)
                g.FillRectangle(b, r)
            End Using
            Dim text As String = If(group.Header, "")
            Dim tr As New Rectangle(r.X + 8, r.Y, r.Width - 16, r.Height)
            TextRenderer.DrawText(g, text, GroupFont, tr, UiTheme.Accent, TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.EndEllipsis)
            ' a thin line after the title, like Explorer
            Dim w As Integer = TextRenderer.MeasureText(g, text, GroupFont, tr.Size, TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix).Width
            Dim lineX As Integer = tr.X + w + 8
            If lineX < r.Right - 8 Then
                Using p As New Pen(UiTheme.Border)
                    Dim y As Integer = r.Y + r.Height \ 2
                    g.DrawLine(p, lineX, y, r.Right - 8, y)
                End Using
            End If
        End Using
        Return True
    End Function

    Protected Overrides Sub OnDrawColumnHeader(e As DrawListViewColumnHeaderEventArgs)
        Using b As New SolidBrush(UiTheme.Back), p As New Pen(UiTheme.Border)
            e.Graphics.FillRectangle(b, e.Bounds)
            e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1)
            e.Graphics.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 5)
        End Using
        Dim flags = TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine
        flags = flags Or If(e.Header.TextAlign = HorizontalAlignment.Right, TextFormatFlags.Right, TextFormatFlags.Left)
        Dim r As New Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height)
        TextRenderer.DrawText(e.Graphics, e.Header.Text, UiTheme.SmallFont, r, UiTheme.SubText, flags)
    End Sub
    ''' <summary>
    ''' The last column fills the rest of the width, so no empty, light header strip is left on the right
    ''' (Windows draws that part itself, outside the owner-drawn columns).
    ''' </summary>
    Private _filling As Boolean
    Private Sub FillLastColumn()
        ' ListView resizes itself inside its own constructor, before its column list exists: check the handle first
        If _filling OrElse Not IsHandleCreated OrElse Columns Is Nothing OrElse Columns.Count = 0 Then Return
        _filling = True
        Try
            Dim others As Integer = 0
            For i As Integer = 0 To Columns.Count - 2
                others += Columns(i).Width
            Next
            Dim last = Columns(Columns.Count - 1)
            If last.Tag Is Nothing Then last.Tag = last.Width          ' the width it was made with is its minimum
            ' fills the free width, and shrinks (down to 60 px) rather than causing a sideways scroll bar
            Dim want As Integer = Math.Max(60, ClientSize.Width - others)
            If last.Width <> want Then last.Width = want
        Finally
            _filling = False
        End Try
    End Sub
    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        BeginInvoke(Sub() FillLastColumn())
    End Sub
    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        FillLastColumn()
    End Sub
    Protected Overrides Sub OnColumnWidthChanged(e As ColumnWidthChangedEventArgs)
        MyBase.OnColumnWidthChanged(e)
        If e.ColumnIndex < Columns.Count - 1 Then FillLastColumn()
    End Sub
    ' ---------- sorting by clicking a column header ----------
    Private _sortColumn As Integer = -1
    Private _sortDescending As Boolean

    ''' <summary>Back to the order the items were added in (until a header is clicked again).</summary>
    Public Sub ResetSort()
        _sortColumn = -1
        _sortDescending = False
        ListViewItemSorter = Nothing
    End Sub

    Protected Overrides Sub OnColumnClick(e As ColumnClickEventArgs)
        MyBase.OnColumnClick(e)
        If e.Column = _sortColumn Then
            _sortDescending = Not _sortDescending
        Else
            _sortColumn = e.Column
            _sortDescending = False
        End If
        ListViewItemSorter = New ColumnSorter(_sortColumn, _sortDescending)
        Sort()
    End Sub

    ''' <summary>Compares the clicked column: by the number or date in the cell's Tag when there is one, else by text.</summary>
    Private Class ColumnSorter
        Implements System.Collections.IComparer
        Private ReadOnly _col As Integer
        Private ReadOnly _desc As Boolean
        Public Sub New(col As Integer, desc As Boolean)
            _col = col
            _desc = desc
        End Sub
        Public Function Compare(x As Object, y As Object) As Integer Implements System.Collections.IComparer.Compare
            Dim a = TryCast(x, ListViewItem), b = TryCast(y, ListViewItem)
            If a Is Nothing OrElse b Is Nothing Then Return 0
            Dim ca = If(_col < a.SubItems.Count, a.SubItems(_col), Nothing)
            Dim cb = If(_col < b.SubItems.Count, b.SubItems(_col), Nothing)
            Dim r As Integer
            If ca IsNot Nothing AndAlso cb IsNot Nothing AndAlso TypeOf ca.Tag Is IComparable AndAlso ca.Tag IsNot Nothing AndAlso cb.Tag IsNot Nothing AndAlso ca.Tag.GetType() Is cb.Tag.GetType() Then
                r = DirectCast(ca.Tag, IComparable).CompareTo(cb.Tag)
            Else
                r = String.Compare(If(ca?.Text, ""), If(cb?.Text, ""), StringComparison.CurrentCultureIgnoreCase)
            End If
            Return If(_desc, -r, r)
        End Function
    End Class

    ''' <summary>Rows are drawn here (Details view) so selected rows stay readable in both themes.</summary>
    Protected Overrides Sub OnDrawItem(e As DrawListViewItemEventArgs)
        e.DrawDefault = View <> View.Details
    End Sub

    Protected Overrides Sub OnDrawSubItem(e As DrawListViewSubItemEventArgs)
        If View <> View.Details OrElse e.Item Is Nothing Then
            e.DrawDefault = True
            Return
        End If
        Dim g = e.Graphics
        Dim r As Rectangle = e.Bounds
        Dim selected As Boolean = e.Item.Selected
        Using b As New SolidBrush(If(selected, UiTheme.AccentSoft, UiTheme.Surface))
            g.FillRectangle(b, r)
        End Using
        Dim fore As Color = If(e.Item.UseItemStyleForSubItems OrElse e.SubItem Is Nothing, e.Item.ForeColor, e.SubItem.ForeColor)
        If fore.IsEmpty OrElse fore = SystemColors.WindowText Then fore = UiTheme.Text
        Dim x As Integer = r.X + 6
        If e.ColumnIndex = 0 AndAlso CheckBoxes Then
            DrawCheck(g, New Rectangle(r.X + 4, r.Y + (r.Height - 14) \ 2, 14, 14), e.Item.Checked)
            x = r.X + 24
        End If
        If e.ColumnIndex = 0 AndAlso SmallImageList IsNot Nothing Then
            Dim img As Image = Nothing
            If e.Item.ImageIndex >= 0 AndAlso e.Item.ImageIndex < SmallImageList.Images.Count Then
                img = SmallImageList.Images(e.Item.ImageIndex)
            ElseIf Not String.IsNullOrEmpty(e.Item.ImageKey) AndAlso SmallImageList.Images.ContainsKey(e.Item.ImageKey) Then
                img = SmallImageList.Images(e.Item.ImageKey)
            End If
            Dim sz As Size = SmallImageList.ImageSize
            If img IsNot Nothing Then g.DrawImage(img, New Rectangle(x, r.Y + (r.Height - sz.Height) \ 2, sz.Width, sz.Height))
            x += sz.Width + 6
        End If
        Dim flags = TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix
        If e.Header IsNot Nothing AndAlso e.Header.TextAlign = HorizontalAlignment.Right Then flags = flags Or TextFormatFlags.Right
        Dim text As String = If(e.ColumnIndex = 0, e.Item.Text, If(e.SubItem?.Text, ""))
        Dim badge As String = If(e.ColumnIndex = 0 AndAlso BadgeFor IsNot Nothing, BadgeFor(e.Item), Nothing)
        If String.IsNullOrEmpty(badge) Then
            TextRenderer.DrawText(g, text, Font, New Rectangle(x, r.Y, Math.Max(0, r.Right - x - 6), r.Height), fore, flags)
        Else
            ' the name, then a small coloured mark such as "New" (the name is shortened first when space is short)
            Dim bw As Integer = TextRenderer.MeasureText(g, badge, UiTheme.SmallFont).Width
            Dim avail As Integer = Math.Max(0, r.Right - x - 6 - bw - 6)
            Dim tw As Integer = Math.Min(avail, TextRenderer.MeasureText(g, text, Font, New Size(Integer.MaxValue, r.Height), TextFormatFlags.NoPrefix).Width)
            TextRenderer.DrawText(g, text, Font, New Rectangle(x, r.Y, tw, r.Height), fore, flags)
            TextRenderer.DrawText(g, badge, UiTheme.SmallFont, New Rectangle(x + tw + 6, r.Y, bw, r.Height), UiTheme.Danger,
                                  TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
        End If
    End Sub

    ''' <summary>An optional small mark drawn after an item's name (e.g. "New"); Nothing = none.</summary>
    Public Property BadgeFor As Func(Of ListViewItem, String)

    ''' <summary>A tick box in the theme's colours (the native one stays where Windows expects the click).</summary>
    Private Shared Sub DrawCheck(g As Graphics, box As Rectangle, checkedState As Boolean)
        g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
        Using path = UiTheme.RoundedRect(New RectangleF(box.X + 0.5F, box.Y + 0.5F, box.Width - 1, box.Height - 1), 3)
            If checkedState Then
                Using b As New SolidBrush(UiTheme.Accent)
                    g.FillPath(b, path)
                End Using
                Using p As New Pen(UiTheme.AccentText, 1.8F)
                    g.DrawLines(p, {New PointF(box.X + 3.2F, box.Y + 7.2F), New PointF(box.X + 6F, box.Y + 10F), New PointF(box.X + 11F, box.Y + 4.2F)})
                End Using
            Else
                Using b As New SolidBrush(UiTheme.Surface), p As New Pen(UiTheme.SubText, 1.2F)
                    g.FillPath(b, path)
                    g.DrawPath(p, path)
                End Using
            End If
        End Using
        g.SmoothingMode = Drawing2D.SmoothingMode.Default
    End Sub
End Class

''' <summary>A panel with a 1-pixel border in the theme's border colour.</summary>
Public Class BorderPanel
    Inherits Panel
    Public Sub New()
        DoubleBuffered = True
        ResizeRedraw = True
    End Sub
    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Using p As New Pen(UiTheme.Border)
            e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1)
        End Using
    End Sub
    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        e.Graphics.Clear(UiTheme.Surface)
    End Sub
End Class
