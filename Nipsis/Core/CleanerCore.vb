Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Threading

''' <summary>One thing the disk cleaner can empty: a set of folders (and file patterns) or the Recycle Bin.</summary>
Public Class CleanTarget
    Public Property Id As String
    ''' <summary>English name (shown through Tr).</summary>
    Public Property Name As String
    ''' <summary>"Windows" or "Browsers" (shown through Tr).</summary>
    Public Property Group As String
    Public Property Description As String
    ''' <summary>Folders, with %VARIABLES% and "*" for any one folder name (e.g. browser profiles).</summary>
    Public Property Folders As New List(Of String)
    ''' <summary>File name pattern inside the folders.</summary>
    Public Property Pattern As String = "*"
    Public Property Recursive As Boolean = True
    ''' <summary>Only files not changed for this many hours are removed (programs may still be using newer ones).</summary>
    Public Property MinAgeHours As Integer = 0
    ''' <summary>Process names (without .exe) that must be closed first, e.g. a browser for its cache.</summary>
    Public Property NeedsClosed As New List(Of String)
    Public Property IsRecycleBin As Boolean
    Public Property CheckedByDefault As Boolean = True
End Class

Public Class CleanScanResult
    Public Property Target As CleanTarget
    Public Property Files As New List(Of String)
    Public Property Bytes As Long
    ''' <summary>Set when the target was skipped (e.g. the browser is running).</summary>
    Public Property SkipReason As String = ""
End Class

Public Class CleanResult
    Public Property FreedBytes As Long
    Public Property Deleted As Integer
    ''' <summary>Files in use or without permission; they are simply left alone.</summary>
    Public Property Failed As Integer
End Class

''' <summary>Finds and deletes junk files. Never follows junctions/symlinks, never touches folders outside the list.</summary>
Public Module CleanerCore

    Public Function DefaultTargets() As List(Of CleanTarget)
        Dim l As New List(Of CleanTarget)
        l.Add(New CleanTarget With {.Id = "user_temp", .Group = "Windows", .Name = "Temporary files (your account)",
              .Description = "Files programs left in your Temp folder. Only files older than a day are removed.",
              .Folders = {"%TEMP%"}.ToList(), .MinAgeHours = 24})
        l.Add(New CleanTarget With {.Id = "win_temp", .Group = "Windows", .Name = "Temporary files (Windows)",
              .Description = "Windows' own Temp folder. Only files older than a day are removed.",
              .Folders = {"%WINDIR%\Temp"}.ToList(), .MinAgeHours = 24})
        l.Add(New CleanTarget With {.Id = "thumbs", .Group = "Windows", .Name = "Thumbnail cache",
              .Description = "Small pictures Explorer keeps for previews. Windows makes them again when needed.",
              .Folders = {"%LOCALAPPDATA%\Microsoft\Windows\Explorer"}.ToList(), .Pattern = "thumbcache_*.db", .Recursive = False})
        l.Add(New CleanTarget With {.Id = "wu_cache", .Group = "Windows", .Name = "Windows Update downloads",
              .Description = "Update files that were already installed.",
              .Folders = {"%WINDIR%\SoftwareDistribution\Download"}.ToList(), .MinAgeHours = 24})
        l.Add(New CleanTarget With {.Id = "delivery_opt", .Group = "Windows", .Name = "Delivery Optimization cache",
              .Description = "Update pieces Windows shares with other PCs.",
              .Folders = {"%WINDIR%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"}.ToList()})
        l.Add(New CleanTarget With {.Id = "wer", .Group = "Windows", .Name = "Error reports",
              .Description = "Crash reports that were sent or are waiting to be sent to Microsoft.",
              .Folders = {"%PROGRAMDATA%\Microsoft\Windows\WER\ReportArchive", "%PROGRAMDATA%\Microsoft\Windows\WER\ReportQueue",
                          "%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive", "%LOCALAPPDATA%\Microsoft\Windows\WER\ReportQueue"}.ToList()})
        l.Add(New CleanTarget With {.Id = "dumps", .Group = "Windows", .Name = "Crash dumps",
              .Description = "Memory dumps from crashed programs and blue screens.",
              .Folders = {"%LOCALAPPDATA%\CrashDumps", "%WINDIR%\Minidump"}.ToList()})
        l.Add(New CleanTarget With {.Id = "shaders", .Group = "Windows", .Name = "Graphics shader cache",
              .Description = "DirectX, NVIDIA and AMD shader caches. Games rebuild them, so the first start can be slower.",
              .Folders = {"%LOCALAPPDATA%\D3DSCache", "%LOCALAPPDATA%\NVIDIA\DXCache", "%LOCALAPPDATA%\NVIDIA\GLCache",
                          "%LOCALAPPDATA%\AMD\DxCache", "%LOCALAPPDATA%\AMD\GLCache"}.ToList(), .CheckedByDefault = False})
        l.Add(New CleanTarget With {.Id = "recycle", .Group = "Windows", .Name = "Recycle Bin",
              .Description = "Files you deleted. They cannot be restored afterwards.", .IsRecycleBin = True, .CheckedByDefault = False})

        l.Add(Browser("chrome", "Google Chrome", "%LOCALAPPDATA%\Google\Chrome\User Data", "chrome"))
        l.Add(Browser("edge", "Microsoft Edge", "%LOCALAPPDATA%\Microsoft\Edge\User Data", "msedge"))
        l.Add(Browser("brave", "Brave", "%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data", "brave"))
        l.Add(Browser("vivaldi", "Vivaldi", "%LOCALAPPDATA%\Vivaldi\User Data", "vivaldi"))
        l.Add(New CleanTarget With {.Id = "opera", .Group = "Browsers", .Name = "Opera",
              .Description = "Cached web pages and pictures. Your history, passwords and cookies stay.",
              .Folders = {"%LOCALAPPDATA%\Opera Software\Opera Stable\Cache", "%LOCALAPPDATA%\Opera Software\Opera GX Stable\Cache"}.ToList(),
              .NeedsClosed = {"opera"}.ToList()})
        l.Add(New CleanTarget With {.Id = "firefox", .Group = "Browsers", .Name = "Mozilla Firefox",
              .Description = "Cached web pages and pictures. Your history, passwords and cookies stay.",
              .Folders = {"%LOCALAPPDATA%\Mozilla\Firefox\Profiles\*\cache2", "%LOCALAPPDATA%\Mozilla\Firefox\Profiles\*\startupCache"}.ToList(),
              .NeedsClosed = {"firefox"}.ToList()})
        Return l
    End Function

    ''' <summary>A Chromium browser: the caches of every profile ("Default", "Profile 1"...).</summary>
    Private Function Browser(id As String, name As String, userData As String, process As String) As CleanTarget
        Return New CleanTarget With {.Id = id, .Group = "Browsers", .Name = name,
            .Description = "Cached web pages and pictures. Your history, passwords and cookies stay.",
            .Folders = {userData & "\*\Cache", userData & "\*\Code Cache", userData & "\*\GPUCache",
                        userData & "\*\Service Worker\CacheStorage", userData & "\ShaderCache", userData & "\GrShaderCache"}.ToList(),
            .NeedsClosed = {process}.ToList()}
    End Function

    ' ---------- folders ----------

    Private ReadOnly Recurse As New EnumerationOptions With {
        .RecurseSubdirectories = True, .IgnoreInaccessible = True, .AttributesToSkip = FileAttributes.ReparsePoint}
    Private ReadOnly TopOnly As New EnumerationOptions With {
        .RecurseSubdirectories = False, .IgnoreInaccessible = True, .AttributesToSkip = FileAttributes.ReparsePoint}

    ''' <summary>
    ''' Expands %VARIABLES% and "*" folder names: "C:\Users\me\Profiles\*\cache2" gives every existing cache2 folder.
    ''' Only folders that exist are returned; reparse points (junctions, links) are never followed.
    ''' </summary>
    Public Function ExpandFolders(pattern As String) As List(Of String)
        Dim result As New List(Of String)
        Dim expanded As String = Environment.ExpandEnvironmentVariables(pattern)
        If expanded.Contains("%"c) Then Return result                      ' an unknown variable: skip
        Dim parts As String() = expanded.Split(New Char() {"\"c, "/"c})
        Dim current As New List(Of String)
        If parts(0) = "" Then
            current.Add(Path.DirectorySeparatorChar.ToString())             ' "/..." (tests on Linux)
        ElseIf parts(0).EndsWith(":") Then
            current.Add(parts(0) & Path.DirectorySeparatorChar)              ' "C:" -> "C:\"
        Else
            Return result                                                    ' only full paths
        End If
        For i As Integer = 1 To parts.Length - 1
            Dim seg As String = parts(i)
            If seg = "" Then Continue For
            Dim nextList As New List(Of String)
            For Each folderPath In current
                If seg.Contains("*"c) OrElse seg.Contains("?"c) Then
                    Try
                        For Each d In Directory.EnumerateDirectories(folderPath, seg, TopOnly)
                            nextList.Add(d)
                        Next
                    Catch
                    End Try
                Else
                    Dim d As String = Path.Combine(folderPath, seg)
                    If Directory.Exists(d) AndAlso Not IsReparsePoint(d) Then nextList.Add(d)
                End If
            Next
            current = nextList
            If current.Count = 0 Then Exit For
        Next
        Return current
    End Function

    Private Function IsReparsePoint(folderPath As String) As Boolean
        Try
            Return (File.GetAttributes(folderPath) And FileAttributes.ReparsePoint) <> 0
        Catch
            Return True
        End Try
    End Function

    ''' <summary>Names of the processes in NeedsClosed that are running now.</summary>
    Public Function RunningBlockers(t As CleanTarget) As List(Of String)
        Dim running As New List(Of String)
        For Each p In t.NeedsClosed
            Try
                Dim procs = Process.GetProcessesByName(p)
                If procs.Length > 0 Then running.Add(p)
                For Each x In procs
                    x.Dispose()
                Next
            Catch
            End Try
        Next
        Return running
    End Function

    ''' <summary>Lists the files a target would delete (nothing is deleted).</summary>
    Public Function Scan(t As CleanTarget, Optional ct As CancellationToken = Nothing) As CleanScanResult
        Dim r As New CleanScanResult With {.Target = t}
        If t.IsRecycleBin Then
            r.Bytes = RecycleBinSize()
            Return r
        End If
        Dim blockers = RunningBlockers(t)
        If blockers.Count > 0 Then
            r.SkipReason = Lang.Tr("Close {0} first", t.Name)
            Return r
        End If
        Dim limit As DateTime = DateTime.Now.AddHours(-t.MinAgeHours)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each folder In t.Folders
            For Each folderPath In ExpandFolders(folder)
                Try
                    For Each fi In New DirectoryInfo(folderPath).EnumerateFiles(t.Pattern, If(t.Recursive, Recurse, TopOnly))
                        ct.ThrowIfCancellationRequested()
                        If t.MinAgeHours > 0 AndAlso fi.LastWriteTime > limit Then Continue For
                        If Not seen.Add(fi.FullName) Then Continue For
                        r.Files.Add(fi.FullName)
                        r.Bytes += fi.Length
                    Next
                Catch ex As OperationCanceledException
                    Throw
                Catch
                End Try
            Next
        Next
        Return r
    End Function

    ''' <summary>Deletes the scanned files; files in use are skipped. Empty folders left behind are removed too.</summary>
    Public Function Clean(scan As CleanScanResult, Optional ct As CancellationToken = Nothing) As CleanResult
        Dim res As New CleanResult()
        If scan.SkipReason <> "" Then Return res
        If scan.Target.IsRecycleBin Then
            Dim before As Long = RecycleBinSize()
            If EmptyRecycleBin() Then
                res.FreedBytes = before
                res.Deleted = 1
            Else
                res.Failed = 1
            End If
            Return res
        End If
        Dim dirs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each f In scan.Files
            ct.ThrowIfCancellationRequested()
            Try
                Dim fi As New FileInfo(f)
                If Not fi.Exists Then Continue For
                Dim len As Long = fi.Length
                If (fi.Attributes And FileAttributes.ReadOnly) <> 0 Then fi.Attributes = fi.Attributes And Not FileAttributes.ReadOnly
                fi.Delete()
                res.FreedBytes += len
                res.Deleted += 1
                dirs.Add(fi.DirectoryName)
            Catch
                res.Failed += 1
            End Try
        Next
        RemoveEmptyFolders(scan.Target, dirs)
        Return res
    End Function

    ''' <summary>Removes folders emptied by the clean, but never the target's own folders.</summary>
    Private Sub RemoveEmptyFolders(t As CleanTarget, dirs As HashSet(Of String))
        If Not t.Recursive Then Return
        Dim roots As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each folder In t.Folders
            For Each d In ExpandFolders(folder)
                roots.Add(Path.TrimEndingDirectorySeparator(d))
            Next
        Next
        For Each d In dirs.OrderByDescending(Function(x) x.Length)
            Dim cur As String = Path.TrimEndingDirectorySeparator(d)
            While cur IsNot Nothing AndAlso Not roots.Contains(cur) AndAlso roots.Any(Function(rt) cur.StartsWith(rt & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                Try
                    If Directory.EnumerateFileSystemEntries(cur).Any() Then Exit While
                    Directory.Delete(cur)
                Catch
                    Exit While
                End Try
                cur = Path.GetDirectoryName(cur)
            End While
        Next
    End Sub

    ' ---------- Recycle Bin ----------

    <StructLayout(LayoutKind.Sequential, Pack:=4)>
    Private Structure SHQUERYRBINFO
        Public cbSize As Integer
        Public i64Size As Long
        Public i64NumItems As Long
    End Structure

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Private Function SHQueryRecycleBin(pszRootPath As String, ByRef pSHQueryRBInfo As SHQUERYRBINFO) As Integer
    End Function

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Private Function SHEmptyRecycleBin(hwnd As IntPtr, pszRootPath As String, dwFlags As Integer) As Integer
    End Function

    Private Const SHERB_NOCONFIRMATION As Integer = 1
    Private Const SHERB_NOPROGRESSUI As Integer = 2
    Private Const SHERB_NOSOUND As Integer = 4

    Public Function RecycleBinSize() As Long
        If Not OperatingSystem.IsWindows() Then Return 0
        Try
            Dim info As New SHQUERYRBINFO With {.cbSize = Marshal.SizeOf(GetType(SHQUERYRBINFO))}
            If SHQueryRecycleBin(Nothing, info) = 0 Then Return info.i64Size
        Catch
        End Try
        Return 0
    End Function

    Public Function EmptyRecycleBin() As Boolean
        If Not OperatingSystem.IsWindows() Then Return False
        Try
            Dim hr As Integer = SHEmptyRecycleBin(IntPtr.Zero, Nothing, SHERB_NOCONFIRMATION Or SHERB_NOPROGRESSUI Or SHERB_NOSOUND)
            ' an already empty bin answers E_UNEXPECTED: that is fine too
            Return hr = 0 OrElse hr = &H8000FFFF
        Catch
            Return False
        End Try
    End Function
End Module
