Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Threading
Imports Microsoft.Win32

''' <summary>A program listed in Windows' "Installed apps".</summary>
Public Class InstalledProgram
    Public Property Name As String = ""
    Public Property Publisher As String = ""
    Public Property Version As String = ""
    Public Property InstallDate As Date?
    ''' <summary>Size the program reported (0 = unknown).</summary>
    Public Property SizeBytes As Long
    Public Property UninstallString As String = ""
    Public Property QuietUninstallString As String = ""
    Public Property InstallLocation As String = ""
    ''' <summary>"HKLM" or "HKCU", and the key under it.</summary>
    Public Property Hive As String = "HKLM"
    Public Property KeyPath As String = ""
    ''' <summary>Windows updates, runtimes marked as system components and similar.</summary>
    Public Property IsSystem As Boolean
End Class

''' <summary>Something a program left behind after it was uninstalled.</summary>
Public Class Leftover
    Public Property IsRegistry As Boolean
    ''' <summary>Folder path, or a registry key like "HKCU\Software\Vendor\App".</summary>
    Public Property Path As String = ""
    Public Property SizeBytes As Long
End Class

''' <summary>
''' Installed programs (the same list as Windows' "Installed apps"), their uninstallers, and a careful search for what
''' they leave behind. Leftovers are only folders and registry keys with the program's own name, never shared ones.
''' </summary>
Public Module UninstallCore

    Private Const UninstallKey As String = "SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"
    Private Const UninstallKey32 As String = "SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"

    Public Function LoadAll() As List(Of InstalledProgram)
        Dim l As New List(Of InstalledProgram)
        If Not OperatingSystem.IsWindows() Then Return l
        Read(Registry.LocalMachine, "HKLM", UninstallKey, l)
        Read(Registry.LocalMachine, "HKLM", UninstallKey32, l)
        Read(Registry.CurrentUser, "HKCU", UninstallKey, l)
        ' the same program can be listed twice (32 and 64-bit parts): keep one
        Return l.GroupBy(Function(p) p.Name & "|" & p.Version, StringComparer.OrdinalIgnoreCase).Select(Function(g) g.First()).
                 OrderBy(Function(p) p.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
    End Function

    Private Sub Read(root As RegistryKey, hive As String, key As String, l As List(Of InstalledProgram))
        Try
            Using k = root.OpenSubKey(key)
                If k Is Nothing Then Return
                For Each n In k.GetSubKeyNames()
                    Try
                        Using s = k.OpenSubKey(n)
                            If s Is Nothing Then Continue For
                            Dim name As String = TryCast(s.GetValue("DisplayName"), String)
                            If String.IsNullOrWhiteSpace(name) Then Continue For
                            Dim p As New InstalledProgram With {
                                .Name = name.Trim(), .Publisher = If(TryCast(s.GetValue("Publisher"), String), "").Trim(),
                                .Version = If(TryCast(s.GetValue("DisplayVersion"), String), "").Trim(),
                                .UninstallString = If(TryCast(s.GetValue("UninstallString"), String), "").Trim(),
                                .QuietUninstallString = If(TryCast(s.GetValue("QuietUninstallString"), String), "").Trim(),
                                .InstallLocation = Environment.ExpandEnvironmentVariables(If(TryCast(s.GetValue("InstallLocation"), String), "")).Trim().Trim(""""c),
                                .Hive = hive, .KeyPath = key & "\" & n}
                            Dim size = s.GetValue("EstimatedSize")
                            If TypeOf size Is Integer Then p.SizeBytes = CLng(CUInt(CInt(size) And &H7FFFFFFF)) * 1024
                            p.InstallDate = ParseInstallDate(TryCast(s.GetValue("InstallDate"), String))
                            Dim sysComp = s.GetValue("SystemComponent")
                            p.IsSystem = (TypeOf sysComp Is Integer AndAlso CInt(sysComp) = 1) OrElse
                                         s.GetValue("ParentKeyName") IsNot Nothing OrElse
                                         String.Equals(TryCast(s.GetValue("ReleaseType"), String), "Update", StringComparison.OrdinalIgnoreCase) OrElse
                                         String.Equals(TryCast(s.GetValue("ReleaseType"), String), "Security Update", StringComparison.OrdinalIgnoreCase) OrElse
                                         p.UninstallString = ""
                            l.Add(p)
                        End Using
                    Catch
                    End Try
                Next
            End Using
        Catch ex As Exception
            Log.Write("Could not read " & key, ex)
        End Try
    End Sub

    ''' <summary>"20240131" -> 31 Jan 2024.</summary>
    Public Function ParseInstallDate(s As String) As Date?
        If s Is Nothing OrElse s.Length < 8 Then Return Nothing
        Dim d As Date
        If Date.TryParseExact(s.Substring(0, 8), "yyyyMMdd", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None, d) Then Return d
        Return Nothing
    End Function

    ''' <summary>
    ''' The program and arguments to run. Windows Installer entries ("MsiExec.exe /I{...}") are turned into a removal
    ''' ("/X{...}"), since /I would open the repair window instead.
    ''' </summary>
    Public Function UninstallCommand(p As InstalledProgram) As (Exe As String, Args As String)
        Dim cmd As String = p.UninstallString
        Dim msi = Regex.Match(cmd, "msiexec(\.exe)?\s+/[IX]\s*(\{[0-9A-Fa-f\-]{36}\})", RegexOptions.IgnoreCase)
        If msi.Success Then Return (Path.Combine(Environment.SystemDirectory, "msiexec.exe"), "/X" & msi.Groups(2).Value)
        Dim exe As String = StartupCore.ParseCommandPath(cmd)
        Dim expanded As String = Environment.ExpandEnvironmentVariables(cmd).Trim()
        Dim rest As String = ""
        If expanded.StartsWith("""") Then
            Dim e As Integer = expanded.IndexOf(""""c, 1)
            If e > 0 Then rest = expanded.Substring(e + 1).Trim()
        ElseIf expanded.Length > exe.Length Then
            rest = expanded.Substring(exe.Length).Trim()
        End If
        Return (exe, rest)
    End Function

    ''' <summary>Runs the program's own uninstaller and waits for it. Returns True when the program is gone from the list.</summary>
    Public Function Uninstall(p As InstalledProgram, ct As CancellationToken) As Boolean
        Dim c = UninstallCommand(p)
        If c.Exe = "" Then Throw New InvalidOperationException(Lang.Tr("This program has no uninstaller."))
        Log.Write("Uninstalling " & p.Name & ": " & c.Exe & " " & c.Args)
        Using proc = Process.Start(New ProcessStartInfo(c.Exe, c.Args) With {.UseShellExecute = True})
            If proc IsNot Nothing Then
                While Not proc.WaitForExit(500)
                    ct.ThrowIfCancellationRequested()
                End While
            End If
        End Using
        ' many uninstallers start a copy of themselves and close at once: keep waiting (up to 10 minutes) while such
        ' a copy runs and the program is still listed
        Dim exeName As String = Path.GetFileNameWithoutExtension(c.Exe)
        Dim limit As DateTime = DateTime.UtcNow.AddMinutes(10)
        While DateTime.UtcNow < limit AndAlso StillInstalled(p)
            ct.ThrowIfCancellationRequested()
            If Not UninstallerRunning(exeName) Then Exit While
            Thread.Sleep(1500)
        End While
        Return Not StillInstalled(p)
    End Function

    ''' <summary>An uninstaller process is still running (its own name, or the copies common installers start).</summary>
    Public Function UninstallerRunning(exeName As String) As Boolean
        For Each pr In Process.GetProcesses()
            Try
                Dim n As String = pr.ProcessName
                If n.Equals(exeName, StringComparison.OrdinalIgnoreCase) OrElse n.StartsWith("Au_", StringComparison.OrdinalIgnoreCase) OrElse
                   n.StartsWith("Un_", StringComparison.OrdinalIgnoreCase) OrElse n.StartsWith("unins", StringComparison.OrdinalIgnoreCase) Then Return True
            Catch
            Finally
                pr.Dispose()
            End Try
        Next
        Return False
    End Function

    Public Function StillInstalled(p As InstalledProgram) As Boolean
        Try
            Using k = If(p.Hive = "HKCU", Registry.CurrentUser, Registry.LocalMachine).OpenSubKey(p.KeyPath)
                Return k IsNot Nothing
            End Using
        Catch
            Return True
        End Try
    End Function

    ' ---------- leftovers ----------

    ''' <summary>Names too general to ever be treated as one program's own folder or key.</summary>
    Private ReadOnly Generic As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "Microsoft", "Windows", "Common Files", "Microsoft Shared", "Intel", "AMD", "NVIDIA", "NVIDIA Corporation", "Google",
        "Mozilla", "Adobe", "Apple", "Packages", "Programs", "Temp", "Classes", "Policies", "Wow6432Node", "Software", "Microsoft Corporation",
        "Installer", "Package Cache", "Steam", "Games", "Tools", "Update", "Updater", "Logs", "Cache", "Data", "Users", "Public", "System",
        "Realtek", "Corsair", "Logitech", "Razer", "ASUS", "MSI", "Dell", "HP", "Lenovo", "Oracle", "Java", "Python", "dotnet", ".NET"}

    ''' <summary>"Foo Bar 2.1.0 (x64)" -> "Foo Bar". Version numbers, bitness and edition marks are removed.</summary>
    Public Function CleanName(name As String) As String
        Dim n As String = If(name, "")
        n = Regex.Replace(n, "\((?:\s*(?:x64|x86|64-bit|32-bit|64 bit|32 bit|amd64|arm64|[a-z]{2}-[a-z]{2})\s*)+\)", "", RegexOptions.IgnoreCase)
        n = Regex.Replace(n, "\s+v?\d+(\.\d+)+.*$", "", RegexOptions.IgnoreCase)
        n = Regex.Replace(n, "\s+(x64|x86|64-bit|32-bit)$", "", RegexOptions.IgnoreCase)
        Return n.Trim().Trim("-"c, ","c).Trim()
    End Function

    Private Function Leaf_(folder As String) As String
        Dim loc As String = folder.TrimEnd("\"c, "/"c)
        Return loc.Substring(loc.LastIndexOfAny({"\"c, "/"c}) + 1)
    End Function

    Private Function Letters(s As String) As String
        Return New String(If(s, "").Where(Function(c) Char.IsLetterOrDigit(c)).ToArray()).ToLowerInvariant()
    End Function

    ''' <summary>
    ''' A folder name that belongs to this program: it contains the program's name (without version) or the program's
    ''' name contains it, ignoring spaces and signs, e.g. "Notepad++" for "Notepad++ (64-bit x64)", "VLC" for "VLC media player".
    ''' </summary>
    Public Function LooksLike(folderName As String, p As InstalledProgram) As Boolean
        Dim f As String = Letters(folderName)
        If f.Length < 3 OrElse Generic.Contains(folderName) Then Return False
        Dim n As String = Letters(CleanName(p.Name))
        If n.Length < 3 Then Return False
        Return f.Contains(n) OrElse n.Contains(f)
    End Function

    ''' <summary>The names a program's own folders and keys may have.</summary>
    Public Function NameCandidates(p As InstalledProgram) As List(Of String)
        Dim l As New List(Of String)
        Dim add = Sub(x As String)
                      x = If(x, "").Trim()
                      If x.Length >= 3 AndAlso Not Generic.Contains(x) AndAlso Not l.Contains(x, StringComparer.OrdinalIgnoreCase) Then l.Add(x)
                  End Sub
        add(p.Name)
        add(CleanName(p.Name))
        If p.InstallLocation <> "" Then
            Dim leaf As String = Leaf_(p.InstallLocation)
            If LooksLike(leaf, p) Then add(leaf)
        End If
        Return l
    End Function

    ''' <summary>
    ''' Folders left behind: the install folder, and folders with the program's name (optionally under its publisher's
    ''' folder) in the usual places. A folder that holds another installed program is never offered.
    ''' </summary>
    Public Function FindLeftoverFolders(p As InstalledProgram, roots As IEnumerable(Of String), others As IEnumerable(Of InstalledProgram)) As List(Of Leftover)
        Dim found As New List(Of Leftover)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim otherLocations = others.Where(Function(o) o IsNot p AndAlso o.InstallLocation <> "").
                                   Select(Function(o) Path.TrimEndingDirectorySeparator(o.InstallLocation)).ToList()
        Dim consider = Sub(folder As String)
                           If String.IsNullOrWhiteSpace(folder) Then Return
                           Dim full As String
                           Try
                               full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))
                           Catch
                               Return
                           End Try
                           If Not Directory.Exists(full) OrElse Not seen.Add(full) Then Return
                           If CleanerCore.IsProtectedPath(full) OrElse roots.Any(Function(r) Path.TrimEndingDirectorySeparator(r).Equals(full, StringComparison.OrdinalIgnoreCase)) Then Return
                           ' shared with another program that is still installed: leave it
                           If otherLocations.Any(Function(o) o.Equals(full, StringComparison.OrdinalIgnoreCase) OrElse o.StartsWith(full & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) Then Return
                           If (File.GetAttributes(full) And FileAttributes.ReparsePoint) <> 0 Then Return
                           found.Add(New Leftover With {.Path = full, .SizeBytes = FolderSize(full)})
                       End Sub
        ' the install folder only when its name matches the program: some installers register a shared folder
        ' (a games library, a tools folder) as their location
        If p.InstallLocation <> "" AndAlso Path.IsPathRooted(p.InstallLocation) AndAlso LooksLike(Leaf_(p.InstallLocation), p) Then consider(p.InstallLocation)
        Dim names = NameCandidates(p)
        Dim publisher As String = p.Publisher.Trim().TrimEnd("."c)
        For Each root In roots
            If String.IsNullOrEmpty(root) OrElse Not Directory.Exists(root) Then Continue For
            For Each n In names
                consider(Path.Combine(root, n))
                If publisher.Length >= 3 AndAlso Not Generic.Contains(publisher) Then consider(Path.Combine(root, publisher, n))
            Next
        Next
        Return found
    End Function

    Private Function FolderSize(f As String) As Long
        Try
            Return New DirectoryInfo(f).EnumerateFiles("*", New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True,
                                                                                           .AttributesToSkip = FileAttributes.ReparsePoint}).Sum(Function(x) x.Length)
        Catch
            Return 0
        End Try
    End Function

    ''' <summary>The usual places programs keep files.</summary>
    Public Function LeftoverRoots() As List(Of String)
        Dim profile As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        Return New List(Of String) From {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            If(profile = "", "", Path.Combine(profile, "AppData", "LocalLow")),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)}
    End Function

    ''' <summary>Registry keys with the program's name under Software (and its publisher), plus its uninstall entry if it stayed.</summary>
    Public Function FindLeftoverKeys(p As InstalledProgram) As List(Of Leftover)
        Dim found As New List(Of Leftover)
        If Not OperatingSystem.IsWindows() Then Return found
        Dim publisher As String = p.Publisher.Trim().TrimEnd("."c)
        Dim paths As New List(Of String)
        For Each n In NameCandidates(p)
            For Each sw In {"Software", "Software\WOW6432Node"}
                paths.Add(sw & "\" & n)
                If publisher.Length >= 3 AndAlso Not Generic.Contains(publisher) Then paths.Add(sw & "\" & publisher & "\" & n)
            Next
        Next
        For Each hive In {"HKCU", "HKLM"}
            Dim root As RegistryKey = If(hive = "HKCU", Registry.CurrentUser, Registry.LocalMachine)
            For Each k In paths.Distinct(StringComparer.OrdinalIgnoreCase)
                If hive = "HKCU" AndAlso k.Contains("WOW6432Node") Then Continue For
                Try
                    Using x = root.OpenSubKey(k)
                        If x IsNot Nothing Then found.Add(New Leftover With {.IsRegistry = True, .Path = hive & "\" & k})
                    End Using
                Catch
                End Try
            Next
        Next
        If StillInstalled(p) Then found.Add(New Leftover With {.IsRegistry = True, .Path = p.Hive & "\" & p.KeyPath})
        Return found
    End Function

    ''' <summary>
    ''' Saves a registry key to a .reg file in %AppData%\Nipsis\backups (so it can be put back by double-clicking it)
    ''' and then deletes it.
    ''' </summary>
    Public Function BackupAndDeleteKey(key As String) As String
        Dim folder As String = Directory.CreateDirectory(Path.Combine(AppSettings.DataFolder(), "backups")).FullName
        Dim safe As String = Regex.Replace(key, "[^A-Za-z0-9]+", "_")
        If safe.Length > 80 Then safe = safe.Substring(safe.Length - 80)
        Dim file As String = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss") & "-" & safe & ".reg")
        Dim psi As New ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"), "export """ & key & """ """ & file & """ /y") With {
            .UseShellExecute = False, .CreateNoWindow = True}
        Using pr = Process.Start(psi)
            pr.WaitForExit(30000)
            If pr.ExitCode <> 0 Then Throw New IOException(Lang.Tr("Could not back up {0}; it was not deleted.", key))
        End Using
        Dim cut As Integer = key.IndexOf("\"c)
        Dim root As RegistryKey = If(key.StartsWith("HKCU", StringComparison.OrdinalIgnoreCase), Registry.CurrentUser, Registry.LocalMachine)
        root.DeleteSubKeyTree(key.Substring(cut + 1), False)
        Log.Write("Registry key removed (backup " & file & "): " & key)
        Return file
    End Function
End Module
