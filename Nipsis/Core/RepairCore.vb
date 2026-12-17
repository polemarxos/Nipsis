Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Threading

''' <summary>One Windows repair or check command (SFC, DISM, CHKDSK).</summary>
Public Class RepairTask
    Public Property Id As String = ""
    ''' <summary>English name (shown through Tr).</summary>
    Public Property Name As String = ""
    Public Property Description As String = ""
    ''' <summary>Filled into {0} of the description (e.g. the drive letter).</summary>
    Public Property DescriptionArg As String = ""
    Public Property Exe As String = ""
    Public Property Args As String = ""
    Public Property CheckedByDefault As Boolean
End Class

''' <summary>
''' Windows' own repair and check tools, run one after the other with their output shown live:
''' DISM (checks and repairs the Windows image), SFC (checks and repairs system files), CHKDSK (online scan of the
''' Windows drive) and the component store cleanup (old versions of updated Windows parts).
''' </summary>
Public Module RepairCore

    Public Function Tasks() As List(Of RepairTask)
        Dim sys As String = Environment.SystemDirectory
        Dim dism As String = Path.Combine(sys, "dism.exe")
        Dim winDir As String = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        Dim drive As String = If(String.IsNullOrEmpty(winDir), "C:", If(Path.GetPathRoot(winDir), "C:").TrimEnd("\"c))
        Return New List(Of RepairTask) From {
            New RepairTask With {.Id = "dism_check", .Name = "Quick check of Windows (DISM CheckHealth)",
                .Description = "Asks Windows whether its image is already marked as damaged. Takes seconds and changes nothing.",
                .Exe = dism, .Args = "/Online /Cleanup-Image /CheckHealth"},
            New RepairTask With {.Id = "dism_scan", .Name = "Full check of Windows (DISM ScanHealth)",
                .Description = "Checks every part of the Windows image for damage. Takes several minutes and changes nothing.",
                .Exe = dism, .Args = "/Online /Cleanup-Image /ScanHealth"},
            New RepairTask With {.Id = "dism_restore", .Name = "Repair Windows (DISM RestoreHealth)",
                .Description = "Repairs damaged parts of Windows with good copies from Windows Update. Needs internet; 10-30 minutes. Run it before SFC.",
                .Exe = dism, .Args = "/Online /Cleanup-Image /RestoreHealth", .CheckedByDefault = True},
            New RepairTask With {.Id = "sfc", .Name = "Check and repair system files (SFC /scannow)",
                .Description = "Checks all protected Windows files and replaces damaged ones. 10-20 minutes.",
                .Exe = Path.Combine(sys, "sfc.exe"), .Args = "/scannow", .CheckedByDefault = True},
            New RepairTask With {.Id = "chkdsk", .Name = "Check the Windows drive (CHKDSK /scan)",
                .Description = "Looks for file system errors on {0} while Windows keeps running. If a repair needs a restart, it says so.", .DescriptionArg = drive,
                .Exe = Path.Combine(sys, "chkdsk.exe"), .Args = drive & " /scan"},
            New RepairTask With {.Id = "components_analyze", .Name = "Size of old update files (DISM AnalyzeComponentStore)",
                .Description = "Shows how much space old versions of updated Windows parts take, and whether a cleanup is recommended.",
                .Exe = dism, .Args = "/Online /Cleanup-Image /AnalyzeComponentStore"},
            New RepairTask With {.Id = "components_clean", .Name = "Clean up old update files (DISM StartComponentCleanup)",
                .Description = "Removes old versions of updated Windows parts, like Windows' own monthly cleanup does, but right away. Installed updates stay installed. /ResetBase is not used.",
                .Exe = dism, .Args = "/Online /Cleanup-Image /StartComponentCleanup"}}
    End Function

    ' ---------- running a console program ----------

    <DllImport("kernel32.dll")>
    Private Function GetOEMCP() As Integer
    End Function

    ''' <summary>The code page console programs write in (737 on Greek Windows).</summary>
    Private Function OemEncoding() As Encoding
        Try
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
            If OperatingSystem.IsWindows() Then Return Encoding.GetEncoding(GetOEMCP())
        Catch
        End Try
        Return Encoding.UTF8
    End Function

    ''' <summary>
    ''' Turns a program's output bytes into lines. SFC writes UTF-16 when its output is redirected, DISM and CHKDSK
    ''' write in the console code page; progress lines that are redrawn with a carriage return are passed on each time.
    ''' </summary>
    Public Class OutputDecoder
        Private ReadOnly _oem As Encoding
        Private ReadOnly _onLine As Action(Of String)
        Private ReadOnly _pending As New List(Of Byte)
        Private _utf16 As Boolean?
        Private ReadOnly _line As New StringBuilder()

        Public Sub New(oem As Encoding, onLine As Action(Of String))
            _oem = oem
            _onLine = onLine
        End Sub

        Public Sub Feed(data As Byte(), count As Integer)
            For i As Integer = 0 To count - 1
                _pending.Add(data(i))
            Next
            If Not _utf16.HasValue Then
                If _pending.Count < 8 Then Return
                Dim zeros As Integer = 0
                For i As Integer = 1 To Math.Min(_pending.Count, 64) - 1 Step 2
                    If _pending(i) = 0 Then zeros += 1
                Next
                _utf16 = zeros * 2 >= Math.Min(_pending.Count, 64) \ 2
            End If
            Dim usable As Integer = If(_utf16.Value, _pending.Count - (_pending.Count Mod 2), _pending.Count)
            If usable = 0 Then Return
            Dim text As String = If(_utf16.Value, Encoding.Unicode, _oem).GetString(_pending.GetRange(0, usable).ToArray())
            _pending.RemoveRange(0, usable)
            For Each c In text
                If c = ChrW(10) OrElse c = ChrW(13) Then
                    Flush()
                ElseIf c <> ChrW(0) AndAlso c <> ChrW(&HFEFF) Then
                    _line.Append(c)
                End If
            Next
        End Sub

        Public Sub Flush()
            If _line.Length = 0 Then Return
            Dim s As String = _line.ToString().TrimEnd()
            _line.Clear()
            If s.Trim() <> "" Then _onLine(s)
        End Sub
    End Class

    ''' <summary>Runs a program hidden and passes its output on line by line. Returns its exit code; Stop ends it.</summary>
    Public Function Run(exe As String, args As String, onLine As Action(Of String), ct As CancellationToken) As Integer
        Dim psi As New ProcessStartInfo(exe, args) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True,
            .WorkingDirectory = Environment.SystemDirectory}
        Using p As New Process With {.StartInfo = psi}
            p.Start()
            Dim oem As Encoding = OemEncoding()
            Dim outDec As New OutputDecoder(oem, onLine)
            Dim errDec As New OutputDecoder(oem, onLine)
            Dim pump = Sub(s As Stream, d As OutputDecoder)
                           Dim buf(4095) As Byte
                           Do
                               Dim n As Integer = s.Read(buf, 0, buf.Length)
                               If n <= 0 Then Exit Do
                               SyncLock d
                                   d.Feed(buf, n)
                               End SyncLock
                           Loop
                           SyncLock d
                               d.Flush()
                           End SyncLock
                       End Sub
            Dim t1 As New Thread(Sub() pump(p.StandardOutput.BaseStream, outDec)) With {.IsBackground = True}
            Dim t2 As New Thread(Sub() pump(p.StandardError.BaseStream, errDec)) With {.IsBackground = True}
            t1.Start()
            t2.Start()
            While Not p.WaitForExit(250)
                If ct.IsCancellationRequested Then
                    Try
                        p.Kill(True)
                    Catch
                    End Try
                    p.WaitForExit(5000)
                    ct.ThrowIfCancellationRequested()
                End If
            End While
            t1.Join(5000)
            t2.Join(5000)
            Return p.ExitCode
        End Using
    End Function

    ''' <summary>Plain words for the usual exit codes (DISM and SFC use Windows error numbers, CHKDSK its own).</summary>
    Public Function DescribeExit(taskId As String, code As Integer) As String
        If taskId = "chkdsk" Then
            Select Case code
                Case 0 : Return "No problems were found."
                Case 1 : Return "Errors were found and fixed."
                Case 2 : Return "Finished; small clean-ups were done."
                Case 3 : Return "Errors were found that can only be fixed at a restart. Windows will offer this, or run CHKDSK /F at the next start."
            End Select
        End If
        Select Case code
            Case 0 : Return "Finished without problems."
            Case 3010 : Return "Finished. Restart Windows to complete it."
            Case 87 : Return "This Windows does not support this command."
            Case 5 : Return "Access was denied."
            Case -2146498529 : Return "Windows Update could not supply the repair files. Check the internet connection, or repair from a Windows installation USB."
            Case -2146498554 : Return "Another repair or update is waiting for a restart. Restart Windows and try again."
            Case Else : Return "Finished with code {0}. The log above has the details."
        End Select
    End Function
End Module
