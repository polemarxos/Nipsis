Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Public Class WingetUpdate
    Public Property Name As String = ""
    Public Property Id As String = ""
    Public Property Version As String = ""
    Public Property Available As String = ""
    Public Property Source As String = ""
    ''' <summary>winget shortened the id ("…"), so this one can only be updated with "Update all".</summary>
    Public ReadOnly Property IdTruncated As Boolean
        Get
            Return Id.EndsWith(ChrW(&H2026)) OrElse Id.EndsWith("...")
        End Get
    End Property
End Class

Public Class WingetRun
    Public Property ExitCode As Integer
    Public Property Output As String = ""
End Class

''' <summary>Program updates through Windows' own package manager (winget).</summary>
Public Module WingetCore

    ''' <summary>A Microsoft program (runtimes, Visual C++, .NET, Edge...), by its winget id or name.</summary>
    Public Function IsMicrosoft(u As WingetUpdate) As Boolean
        Return u.Id.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) OrElse u.Name.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Reads the table "winget upgrade" prints. The column titles are translated on non-English Windows, so the
    ''' columns are found from where each title starts in the line above the "-----" line, not from their names.
    ''' </summary>
    Public Function ParseUpgradeTable(output As String) As List(Of WingetUpdate)
        Dim result As New List(Of WingetUpdate)
        If String.IsNullOrEmpty(output) Then Return result
        Dim lines As New List(Of String)
        For Each raw In output.Replace(vbCrLf, vbLf).Split(ChrW(10))
            ' progress spinners are overwritten with \r: keep only what is left after the last one
            Dim l As String = raw
            Dim cr As Integer = l.LastIndexOf(ChrW(13))
            If cr >= 0 Then l = l.Substring(cr + 1)
            lines.Add(l.TrimEnd())
        Next
        Dim dash As Integer = lines.FindIndex(Function(x) x.Length >= 10 AndAlso x.Trim("-"c) = "")
        If dash < 1 Then Return result
        Dim header As String = lines(dash - 1)
        Dim starts As New List(Of Integer)
        For i As Integer = 0 To header.Length - 1
            If header(i) <> " "c AndAlso (i = 0 OrElse header(i - 1) = " "c) Then starts.Add(i)
        Next
        If starts.Count < 4 Then Return result
        For r As Integer = dash + 1 To lines.Count - 1
            Dim line As String = lines(r)
            If line.Trim() = "" Then Exit For
            If line.Length <= starts(3) Then Exit For                  ' "3 upgrades available." and similar
            Dim cols As New List(Of String)
            For c As Integer = 0 To starts.Count - 1
                Dim a As Integer = starts(c)
                Dim b As Integer = If(c + 1 < starts.Count, starts(c + 1), line.Length)
                If a >= line.Length Then
                    cols.Add("")
                Else
                    cols.Add(line.Substring(a, Math.Min(b, line.Length) - a).Trim())
                End If
            Next
            If cols(1) = "" OrElse cols(1).Contains(" "c) Then Continue For
            result.Add(New WingetUpdate With {.Name = cols(0), .Id = cols(1), .Version = cols(2), .Available = cols(3),
                       .Source = If(cols.Count > 4, cols(4), "")})
        Next
        Return result
    End Function

    ''' <summary>The winget program, or "" when it is not installed.</summary>
    Public Function FindWinget() As String
        ' a winget placed in Nipsis' own tools folder comes first
        Dim own As String = AppTools.FindTool("winget.exe")
        If own <> "" Then Return own
        Dim local As String = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        Dim alias1 As String = Path.Combine(local, "Microsoft\WindowsApps\winget.exe")
        If File.Exists(alias1) Then Return alias1
        For Each folderPath In If(Environment.GetEnvironmentVariable("PATH"), "").Split(Path.PathSeparator)
            Try
                Dim p As String = Path.Combine(folderPath.Trim(), "winget.exe")
                If folderPath.Trim() <> "" AndAlso File.Exists(p) Then Return p
            Catch
            End Try
        Next
        Return ""
    End Function

    Public Async Function RunAsync(args As String, Optional onLine As Action(Of String) = Nothing, Optional ct As CancellationToken = Nothing) As Task(Of WingetRun)
        Dim exe As String = FindWinget()
        If exe = "" Then Throw New FileNotFoundException(Lang.Tr("winget (App Installer) is not installed. Get it from the Microsoft Store."))
        Dim psi As New ProcessStartInfo(exe, args) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True,
            .StandardOutputEncoding = Encoding.UTF8, .StandardErrorEncoding = Encoding.UTF8}
        Dim sb As New StringBuilder()
        Using p As New Process With {.StartInfo = psi}
            AddHandler p.OutputDataReceived, Sub(s, e)
                                                 If e.Data Is Nothing Then Return
                                                 SyncLock sb
                                                     sb.AppendLine(e.Data)
                                                 End SyncLock
                                                 onLine?.Invoke(e.Data)
                                             End Sub
            AddHandler p.ErrorDataReceived, Sub(s, e)
                                                If e.Data Is Nothing Then Return
                                                SyncLock sb
                                                    sb.AppendLine(e.Data)
                                                End SyncLock
                                            End Sub
            p.Start()
            p.BeginOutputReadLine()
            p.BeginErrorReadLine()
            Try
                Await p.WaitForExitAsync(ct)
            Catch ex As OperationCanceledException
                Try
                    p.Kill(True)
                Catch
                End Try
                Throw
            End Try
            Return New WingetRun With {.ExitCode = p.ExitCode, .Output = sb.ToString()}
        End Using
    End Function

    Private Const Common As String = " --accept-source-agreements --disable-interactivity"

    Public Async Function ListUpdatesAsync(Optional ct As CancellationToken = Nothing) As Task(Of List(Of WingetUpdate))
        Dim r = Await RunAsync("upgrade" & Common, Nothing, ct)
        Return ParseUpgradeTable(r.Output)
    End Function

    Public Function UpgradeArgs(id As String) As String
        Return "upgrade --id """ & id.Replace("""", "") & """ --exact --silent --accept-package-agreements" & Common
    End Function

    Public Function UpgradeAllArgs() As String
        Return "upgrade --all --silent --accept-package-agreements" & Common
    End Function
End Module

''' <summary>What winget's exit codes mean, in plain words (codes from winget's own documentation).</summary>
Public Module WingetErrors

    Private ReadOnly Messages As New Dictionary(Of UInteger, String) From {
        {&H8A150011UI, "The downloaded installer does not match the one in winget's catalogue. Try again later."},
        {&H8A150014UI, "winget could not find this program any more."},
        {&H8A15002BUI, "No update that fits this PC was found."},
        {&H8A150049UI, "The Windows Installer (MSI) update failed."},
        {&H8A150061UI, "Another version of the program is already installed."},
        {&H8A150086UI, "The installer downloaded empty. Try again later."},
        {&H8A15008EUI, "The new version installs in a different way than the one you have. Uninstall the program, then install the new version."},
        {&H8A150101UI, "The program is running. Close it and try again."},
        {&H8A150102UI, "Another installation is running. Try again when it has finished."},
        {&H8A150103UI, "Some of the program's files are in use. Close it and try again."},
        {&H8A150104UI, "Something the program needs is missing."},
        {&H8A150105UI, "There is not enough free disk space."},
        {&H8A150106UI, "There is not enough free memory. Close some programs and try again."},
        {&H8A150107UI, "The update needs an internet connection."},
        {&H8A150108UI, "The program's installer failed. Its maker's support may help."},
        {&H8A150109UI, "Restart Windows to finish the update."},
        {&H8A15010AUI, "Restart Windows first, then try again."},
        {&H8A15010BUI, "Windows is restarting to finish the update."},
        {&H8A15010CUI, "The installation was cancelled."},
        {&H8A15010DUI, "A different version of the program is already installed."},
        {&H8A15010EUI, "A newer version is already installed."},
        {&H8A15010FUI, "A policy of your organisation blocks this installation."},
        {&H8A150110UI, "Something the program needs could not be installed."},
        {&H8A150111UI, "Another program is using this one. Close it and try again."},
        {&H8A150113UI, "This version does not support your Windows."},
        {&H8A150114UI, "This program's installer cannot update the installed version. Uninstall it, then install the new version."}}

    ''' <summary>English text for a winget exit code (shown through Tr), or "" when the code is not known.</summary>
    Public Function Describe(exitCode As Integer) As String
        Dim msg As String = Nothing
        Return If(Messages.TryGetValue(CUInt(exitCode And &HFFFFFFFFL), msg), msg, "")
    End Function

    ''' <summary>All the texts (for the translation check in the tests).</summary>
    Public Function AllTexts() As IEnumerable(Of String)
        Return Messages.Values
    End Function
End Module
