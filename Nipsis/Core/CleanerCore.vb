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
    ''' <summary>"Windows", "Programs", "Developer tools", "Browsers" or "Your folders and files" (shown through Tr).</summary>
    Public Property Group As String
    Public Property Description As String
    ''' <summary>
    ''' Folders, with %VARIABLES% and "*" for any one folder name (e.g. browser profiles). An entry may give its own
    ''' file pattern and depth: "folder|*.dmp" or "folder|MEMORY.DMP|top" (top = only that folder, no subfolders).
    ''' </summary>
    Public Property Folders As New List(Of String)
    ''' <summary>Subfolders (names directly inside the folders above) that are left alone, e.g. AI models in .cache.</summary>
    Public Property ExcludeFolders As New List(Of String)
    ''' <summary>A folder or file the user added.</summary>
    Public Property IsCustom As Boolean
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
    ''' <summary>The size of each file in Files (same order), so totals over several items can skip shared files.</summary>
    Public Property Sizes As New List(Of Long)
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
        l.Add(New CleanTarget With {.Id = "dumps", .Group = "Windows", .Name = "Memory dumps (*.dmp)",
              .Description = "Memory dumps (.dmp) Windows and programs write when they crash or hang: blue-screen dumps, MEMORY.DMP, live kernel reports and program crash dumps. Dumps inside error reports belong to Error reports.",
              .Folders = {"%LOCALAPPDATA%\CrashDumps|*.dmp", "%WINDIR%\Minidump|*.dmp", "%WINDIR%|MEMORY.DMP|top",
                          "%WINDIR%\LiveKernelReports|*.dmp"}.ToList()})
        l.Add(New CleanTarget With {.Id = "shaders", .Group = "Windows", .Name = "Graphics shader cache",
              .Description = "DirectX, NVIDIA and AMD shader caches. Games rebuild them, so the first start can be slower.",
              .Folders = {"%LOCALAPPDATA%\D3DSCache", "%LOCALAPPDATA%\NVIDIA\DXCache", "%LOCALAPPDATA%\NVIDIA\GLCache",
                          "%LOCALAPPDATA%\AMD\DxCache", "%LOCALAPPDATA%\AMD\GLCache"}.ToList(), .CheckedByDefault = False})
        l.Add(New CleanTarget With {.Id = "recycle", .Group = "Windows", .Name = "Recycle Bin",
              .Description = "Files you deleted. They cannot be restored afterwards.", .IsRecycleBin = True, .CheckedByDefault = False})

        l.Add(New CleanTarget With {.Id = "nvidia_ota", .Group = "Programs", .Name = "NVIDIA app update downloads",
              .Description = "Driver and NVIDIA app updates (ota-artifacts) kept after they were installed. Often several GB; the NVIDIA app downloads again only what it needs.",
              .Folders = {"%PROGRAMDATA%\NVIDIA Corporation\NVIDIA app\UpdateFramework\ota-artifacts"}.ToList()})

        l.Add(New CleanTarget With {.Id = "nuget", .Group = "Developer tools", .Name = "NuGet packages (.NET)",
              .Description = "Downloaded .NET packages (.nuget\packages) and NuGet's download cache. Projects download what they need again on the next build.",
              .Folders = {"%USERPROFILE%\.nuget\packages", "%LOCALAPPDATA%\NuGet\v3-cache", "%LOCALAPPDATA%\NuGet\plugins-cache"}.ToList(),
              .NeedsClosed = {"devenv"}.ToList()})
        l.Add(New CleanTarget With {.Id = "pip", .Group = "Developer tools", .Name = "pip cache (Python)",
              .Description = "Python packages pip downloaded before (pip\cache). Installed packages are not touched.",
              .Folders = {"%LOCALAPPDATA%\pip\cache"}.ToList()})
        l.Add(New CleanTarget With {.Id = "uv", .Group = "Developer tools", .Name = "uv cache (Python)",
              .Description = "Only uv's download cache (uv\cache). The Python versions and tools uv installed (uv\python, uv\tools) stay.",
              .Folders = {"%LOCALAPPDATA%\uv\cache"}.ToList(), .NeedsClosed = {"uv"}.ToList()})
        l.Add(New CleanTarget With {.Id = "dotcache", .Group = "Developer tools", .Name = "Program caches (.cache)",
              .Description = "Caches that command-line tools keep in your .cache folder. AI models (Hugging Face, PyTorch, Whisper) are kept; they have their own item.",
              .Folders = {"%USERPROFILE%\.cache"}.ToList(), .ExcludeFolders = AiModelFolders.ToList()})
        l.Add(New CleanTarget With {.Id = "dotcache_models", .Group = "Developer tools", .Name = "AI models in .cache",
              .Description = "Downloaded AI models (Hugging Face, PyTorch, Whisper). They can be many GB and must be downloaded again before the programs that use them work.",
              .Folders = AiModelFolders.Select(Function(n) "%USERPROFILE%\.cache\" & n).ToList(), .CheckedByDefault = False})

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

    ''' <summary>Folders in .cache that hold downloaded AI models.</summary>
    Public ReadOnly AiModelFolders As String() = {"huggingface", "torch", "whisper"}

    ''' <summary>A cleaner item for a folder (its content, the folder itself stays) or a single file the user added.</summary>
    Public Function CustomTarget(p As String) As CleanTarget
        Dim t As New CleanTarget With {.Id = "custom:" & p, .Group = "Your folders and files", .Name = p, .IsCustom = True}
        If File.Exists(p) Then
            t.Description = "File you added."
            t.Folders = New List(Of String) From {Path.GetDirectoryName(p) & "|" & Path.GetFileName(p) & "|top"}
        Else
            t.Description = "Folder you added: everything inside it is deleted; the folder itself stays."
            t.Folders = New List(Of String) From {p}
        End If
        Return t
    End Function

    ''' <summary>
    ''' Folders whose content must never be emptied in one go: drive roots, Windows, Program Files, ProgramData, the
    ''' user profile and its main folders (inside Windows and Program Files nothing at all).
    ''' </summary>
    Public Function IsProtectedPath(p As String) As Boolean
        If String.IsNullOrWhiteSpace(p) Then Return True
        Dim full As String
        Try
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))
        Catch
            Return True
        End Try
        Dim root As String = Path.GetPathRoot(full)
        If String.IsNullOrEmpty(root) OrElse Path.TrimEndingDirectorySeparator(root).Equals(full, StringComparison.OrdinalIgnoreCase) _
           OrElse root.Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
        Dim exact As Environment.SpecialFolder() = {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.CommonDocuments}
        For Each sf In exact
            Dim f As String = Environment.GetFolderPath(sf)
            If f <> "" AndAlso Path.TrimEndingDirectorySeparator(f).Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Dim users As String = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
        If Not String.IsNullOrEmpty(users) AndAlso Path.TrimEndingDirectorySeparator(users).Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
        For Each sf In {Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86}
            Dim f As String = Environment.GetFolderPath(sf)
            If f = "" Then Continue For
            f = Path.TrimEndingDirectorySeparator(f)
            If f.Equals(full, StringComparison.OrdinalIgnoreCase) OrElse full.StartsWith(f & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    ''' <summary>"folder|pattern|top" -> folder, pattern, recursive (the target's own pattern/depth when not given).</summary>
    Public Function ParseSpec(spec As String, t As CleanTarget) As (Folder As String, Pattern As String, Recursive As Boolean)
        Dim parts As String() = spec.Split("|"c)
        Dim pattern As String = If(parts.Length > 1 AndAlso parts(1) <> "", parts(1), t.Pattern)
        Dim recursive As Boolean = If(parts.Length > 2, Not parts(2).Equals("top", StringComparison.OrdinalIgnoreCase), t.Recursive)
        Return (parts(0), pattern, recursive)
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

    ''' <summary>The name people know a running program by ("devenv" -> "Visual Studio").</summary>
    Private Function ProgramName(process As String, fallback As String) As String
        Select Case process.ToLowerInvariant()
            Case "devenv" : Return "Visual Studio"
            Case "msedge" : Return "Microsoft Edge"
            Case "chrome" : Return "Google Chrome"
            Case "firefox" : Return "Mozilla Firefox"
            Case "uv" : Return "uv"
            Case Else : Return fallback
        End Select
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
            r.SkipReason = Lang.Tr("Close {0} first", ProgramName(blockers(0), t.Name))
            Return r
        End If
        Dim limit As DateTime = DateTime.Now.AddHours(-t.MinAgeHours)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim exclude As New HashSet(Of String)(t.ExcludeFolders, StringComparer.OrdinalIgnoreCase)
        For Each spec In t.Folders
            Dim sp = ParseSpec(spec, t)
            For Each folderPath In ExpandFolders(sp.Folder)
                Try
                    For Each fi In EnumerateTargetFiles(folderPath, sp.Pattern, sp.Recursive, exclude)
                        ct.ThrowIfCancellationRequested()
                        If t.MinAgeHours > 0 AndAlso fi.LastWriteTime > limit Then Continue For
                        If Not seen.Add(fi.FullName) Then Continue For
                        r.Files.Add(fi.FullName)
                        r.Sizes.Add(fi.Length)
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

    ''' <summary>Files in a folder; subfolders named in exclude (directly inside it) are skipped.</summary>
    Private Iterator Function EnumerateTargetFiles(folderPath As String, pattern As String, recursive As Boolean, exclude As HashSet(Of String)) As IEnumerable(Of FileInfo)
        Dim di As New DirectoryInfo(folderPath)
        If Not recursive OrElse exclude.Count = 0 Then
            For Each fi In di.EnumerateFiles(pattern, If(recursive, Recurse, TopOnly))
                Yield fi
            Next
            Return
        End If
        For Each fi In di.EnumerateFiles(pattern, TopOnly)
            Yield fi
        Next
        For Each sd In di.EnumerateDirectories("*", TopOnly)
            If exclude.Contains(sd.Name) Then Continue For
            For Each fi In sd.EnumerateFiles(pattern, Recurse)
                Yield fi
            Next
        Next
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
        Dim roots As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each spec In t.Folders
            Dim sp = ParseSpec(spec, t)
            If Not sp.Recursive Then Continue For
            For Each d In ExpandFolders(sp.Folder)
                roots.Add(Path.TrimEndingDirectorySeparator(d))
            Next
        Next
        If roots.Count = 0 Then Return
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
