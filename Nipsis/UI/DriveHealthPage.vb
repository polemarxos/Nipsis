Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms

''' <summary>Drive Health: health, temperature, SSD wear, data written and power-on time of every drive.</summary>
Public Class DriveHealthPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _notes As Label
    Private _loaded As Boolean

    Public Sub New()
        MyBase.New(Lang.Tr("Drive Health"), Lang.Tr("Health, temperature, wear and total data written of your drives, read from the drives themselves. Nothing is changed."), ChrW(&HEDA2))
        AddButton(Lang.Tr("Refresh"), ButtonKind.Neutral, ChrW(&HE72C), AddressOf LoadList)
        _list = MakeList("Drive|260", "Type|100", "Size|90|r", "Health|100", "Temperature|105|r", "Life left|85|r", "Data written|110|r", "Powered on|110|r", "Errors|70|r")
        _list.ShowItemToolTips = True
        AddHandler _list.SelectedIndexChanged, Sub() ShowNotes()
        _notes = UiTheme.MakeLabel("", True)
        _notes.AutoSize = False
        _notes.Dock = DockStyle.Bottom
        _notes.Height = 64
        _notes.Padding = New Padding(0, 10, 0, 0)
        Body.Controls.Add(Framed(_list))
        Body.Controls.Add(_notes)
    End Sub

    Public Overrides Sub OnShown()
        If Not _loaded Then LoadList()
    End Sub

    Private Async Sub LoadList()
        _loaded = True
        Dim drives As List(Of DriveHealth) = Nothing
        If Not Await RunAsync(Sub(ct) drives = DriveHealthCore.LoadAll(), Lang.Tr("Reading the drives...")) Then Return
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each d In drives
            Dim it As New ListViewItem(If(d.Model <> "", d.Model, Lang.Tr("Disk {0}", d.Number))) With {.Tag = d}
            Dim type As String = (If(d.Bus <> "", d.Bus & " ", "") & If(d.Media <> "", d.Media, "")).Trim()
            it.SubItems.Add(type)
            it.SubItems.Add(Sized(Fmt.Bytes(d.SizeBytes), d.SizeBytes))
            it.SubItems.Add(HealthText(d.Health))
            it.SubItems.Add(If(d.TemperatureC.HasValue, Sized(d.TemperatureC.Value & " °C", d.TemperatureC.Value), Sized("-", -1)))
            it.SubItems.Add(If(d.LifeLeftPercent.HasValue, Sized(d.LifeLeftPercent.Value & " %", d.LifeLeftPercent.Value), Sized("-", -1)))
            it.SubItems.Add(If(d.BytesWritten.HasValue, Sized(TB(d.BytesWritten.Value), d.BytesWritten.Value), Sized("-", -1)))
            it.SubItems.Add(If(d.PowerOnHours.HasValue, Sized(Hours(d.PowerOnHours.Value), d.PowerOnHours.Value), Sized("-", -1)))
            it.SubItems.Add(If(d.Errors.HasValue, Sized(Fmt.Number(d.Errors.Value), d.Errors.Value), Sized("-", -1)))
            it.UseItemStyleForSubItems = False
            For Each c As ListViewItem.ListViewSubItem In it.SubItems
                c.ForeColor = UiTheme.Text
            Next
            Dim healthCell = it.SubItems(3)
            healthCell.ForeColor = If(d.Health = "Healthy", UiTheme.Good, If(d.Health = "", UiTheme.SubText, If(d.Health = "Warning", UiTheme.Warn, UiTheme.Danger)))
            If d.TemperatureC.HasValue AndAlso d.TemperatureC.Value >= 60 Then it.SubItems(4).ForeColor = If(d.TemperatureC.Value >= 70, UiTheme.Danger, UiTheme.Warn)
            If d.LifeLeftPercent.HasValue Then it.SubItems(5).ForeColor = If(d.LifeLeftPercent.Value <= 10, UiTheme.Danger, If(d.LifeLeftPercent.Value <= 20, UiTheme.Warn, UiTheme.Good))
            If d.Errors.HasValue AndAlso d.Errors.Value > 0 Then
                it.SubItems(8).ForeColor = UiTheme.Warn
                If d.Notes.Count = 0 Then d.Notes.Add("The drive reports errors it could not correct. Keep a backup of your files.")
            End If
            it.ToolTipText = String.Join(Environment.NewLine, d.Notes.Select(Function(n) NoteText(n)))
            _list.Items.Add(it)
        Next
        _list.EndUpdate()
        Dim problems As Integer = drives.Where(Function(d) d.Health = "Warning" OrElse d.Health = "Unhealthy" OrElse d.Notes.Count > 0).Count()
        If drives.Count = 0 Then
            SetStatus(Lang.Tr("No drives found."), UiTheme.Warn)
        ElseIf problems = 0 Then
            SetStatus(Lang.Tr("{0} drive(s); all look healthy.", drives.Count), UiTheme.Good)
        Else
            SetStatus(Lang.Tr("{0} drive(s); {1} need attention. Select one to see why.", drives.Count, problems), UiTheme.Warn)
        End If
        If _list.Items.Count > 0 Then _list.Items(0).Selected = True
        ShowNotes()
    End Sub

    ''' <summary>A cell text with a number behind it, so the column sorts by value, not by text.</summary>
    Private Shared Function Sized(text As String, value As Long) As ListViewItem.ListViewSubItem
        Return New ListViewItem.ListViewSubItem() With {.Text = text, .Tag = value}
    End Function

    Private Shared Function HealthText(h As String) As String
        Select Case h
            Case "Healthy" : Return Lang.Tr("Good")
            Case "Warning" : Return Lang.Tr("Warning")
            Case "Unhealthy" : Return Lang.Tr("Failing")
            Case Else : Return Lang.Tr("Unknown")
        End Select
    End Function

    ''' <summary>Data written in TB (GB below 1 TB), as drive makers rate endurance (decimal units).</summary>
    Private Shared Function TB(bytes As Long) As String
        Dim culture = If(Lang.IsGreek, Globalization.CultureInfo.GetCultureInfo("el-GR"), Globalization.CultureInfo.InvariantCulture)
        If bytes >= 1000000000000L Then Return (bytes / 1.0E+12).ToString("0.0", culture) & " TB"
        Return (bytes / 1000000000.0).ToString("0", culture) & " GB"
    End Function

    Private Shared Function Hours(h As Long) As String
        If h < 48 Then Return Lang.Tr("{0} hours", h)
        Dim days As Long = h \ 24
        If days < 365 Then Return Lang.Tr("{0} days", days)
        Return Lang.Tr("{0} years", (days / 365.0).ToString("0.0", If(Lang.IsGreek, Globalization.CultureInfo.GetCultureInfo("el-GR"), Globalization.CultureInfo.InvariantCulture)))
    End Function

    ''' <summary>A note in the app's language; "NOTE187|count" carries a number.</summary>
    Private Shared Function NoteText(n As String) As String
        If n.StartsWith("NOTE187|") Then
            Dim count As Long = 0
            Long.TryParse(n.Substring(8), count)
            Return Lang.Tr("The drive has reported {0} reads it could not correct (SMART 187, ""Uncorrectable Error Count"" in Samsung Magician). Data in those places may have been lost. If the number keeps growing, back up your files and plan a replacement.", Fmt.Number(count))
        End If
        Return Lang.Tr(n)
    End Function

    Private Sub ShowNotes()
        Dim it = _list.SelectedItems.Cast(Of ListViewItem)().FirstOrDefault(Function(i) i IsNot Nothing)
        If it Is Nothing Then
            _notes.Text = ""
            Return
        End If
        Dim d = DirectCast(it.Tag, DriveHealth)
        If d.Notes.Count = 0 Then
            _notes.Text = Lang.Tr("{0}: nothing to worry about.", it.Text)
            _notes.ForeColor = UiTheme.SubText
        Else
            _notes.Text = it.Text & ": " & String.Join(" ", d.Notes.Select(Function(n) NoteText(n)))
            _notes.ForeColor = If(d.Health = "Unhealthy", UiTheme.Danger, UiTheme.Warn)
        End If
    End Sub
End Class
