Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Xml.Linq

''' <summary>The lists of the Uninstall Manager's left pane.</summary>
Public Enum ProgramCategory
    All = 0
    Recent = 1
    Large = 2
    RarelyUsed = 3
    Updates = 4
    StoreApps = 5
    Components = 6
End Enum

''' <summary>Store apps, Windows updates, last-used times and the categories of the Uninstall Manager.</summary>
Partial Public Module UninstallCore

    Public Const RecentDays As Integer = 30
    Public Const NewDays As Integer = 7
    Public Const LargeBytes As Long = 500L * 1024 * 1024
    Public Const RarelyUsedDays As Integer = 90

    ''' <summary>Whether a program belongs in a list of the left pane.</summary>
    Public Function InCategory(p As InstalledProgram, c As ProgramCategory, now As Date) As Boolean
        Dim desktopOrApp As Boolean = p.Kind = ProgramKind.Program OrElse p.Kind = ProgramKind.StoreApp
        Select Case c
            Case ProgramCategory.All : Return p.Kind = ProgramKind.Program
            Case ProgramCategory.Recent : Return desktopOrApp AndAlso p.InstallDate.HasValue AndAlso p.InstallDate.Value >= now.Date.AddDays(-RecentDays)
            Case ProgramCategory.Large : Return desktopOrApp AndAlso p.SizeBytes >= LargeBytes
            Case ProgramCategory.RarelyUsed : Return desktopOrApp AndAlso p.LastUsed.HasValue AndAlso p.LastUsed.Value < now.AddDays(-RarelyUsedDays)
            Case ProgramCategory.Updates : Return p.Kind = ProgramKind.Update
            Case ProgramCategory.StoreApps : Return p.Kind = ProgramKind.StoreApp
            Case ProgramCategory.Components : Return p.Kind = ProgramKind.Component
        End Select
        Return False
    End Function

    ''' <summary>Installed in the last few days: shown with a "New" mark.</summary>
    Public Function IsNew(p As InstalledProgram, now As Date) As Boolean
        Return p.InstallDate.HasValue AndAlso p.InstallDate.Value >= now.Date.AddDays(-NewDays)
    End Function

    ''' <summary>Everything: desktop programs, Store apps and Windows updates, with last-used times.</summary>
    Public Function LoadEverything() As List(Of InstalledProgram)
        Dim l = LoadAll()
        If Not OperatingSystem.IsWindows() Then Return l
        ' the two PowerShell lists take a few seconds each: read them side by side
        Dim apps = Task.Run(Function() LoadStoreApps())
        Dim fixes = Task.Run(Function() LoadHotfixes())
        Try
            l.AddRange(apps.Result)
        Catch ex As Exception
            Log.Write("Could not list Store apps", ex)
        End Try
        Try
            Dim known As New HashSet(Of String)(l.Where(Function(p) p.Kind = ProgramKind.Update).
                                                    SelectMany(Function(p) Regex.Matches(p.Name, "KB\d{6,7}").Cast(Of Match)().Select(Function(m) m.Value)),
                                                StringComparer.OrdinalIgnoreCase)
            l.AddRange(fixes.Result.Where(Function(h) Not known.Contains(h.HotfixId)))
        Catch ex As Exception
            Log.Write("Could not list Windows updates", ex)
        End Try
        Try
            ApplyLastUsed(l, PrefetchTimes())
        Catch ex As Exception
            Log.Write("Could not read last-used times", ex)
        End Try
        Return l
    End Function

    ' ---------- PowerShell ----------

    Private Function RunPowerShell(script As String, Optional timeoutMs As Integer = 60000) As String
        Dim ps As String = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell\v1.0\powershell.exe")
        Dim full As String = "$ErrorActionPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" & script
        Dim psi As New ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " &
                                        Convert.ToBase64String(Encoding.Unicode.GetBytes(full))) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .StandardOutputEncoding = Encoding.UTF8}
        Using p = Process.Start(psi)
            Dim outTask = p.StandardOutput.ReadToEndAsync()
            If Not p.WaitForExit(timeoutMs) Then
                Try
                    p.Kill(True)
                Catch
                End Try
                Return ""
            End If
            Return outTask.Result
        End Using
    End Function

    Private Function Str(e As JsonElement, n As String) As String
        Dim v As JsonElement
        If e.TryGetProperty(n, v) Then
            If v.ValueKind = JsonValueKind.String Then Return v.GetString()
            If v.ValueKind = JsonValueKind.Number OrElse v.ValueKind = JsonValueKind.True OrElse v.ValueKind = JsonValueKind.False Then Return v.GetRawText()
        End If
        Return ""
    End Function

    Private Iterator Function JsonItems(json As String) As IEnumerable(Of JsonElement)
        If String.IsNullOrWhiteSpace(json) Then Return
        Dim doc As JsonDocument
        Try
            doc = JsonDocument.Parse(json)
        Catch
            Return
        End Try
        Using doc
            Dim root = doc.RootElement
            If root.ValueKind = JsonValueKind.Array Then
                For Each e In root.EnumerateArray()
                    Yield e.Clone()
                Next
            ElseIf root.ValueKind = JsonValueKind.Object Then
                Yield root.Clone()
            End If
        End Using
    End Function

    ' ---------- Store apps ----------

    ''' <summary>"CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond" -> "Microsoft Corporation".</summary>
    Public Function PublisherFromCertificate(s As String) As String
        Dim m = Regex.Match(If(s, ""), "(?:^|,\s*)O=(""[^""]+""|[^,]+)")
        If Not m.Success Then m = Regex.Match(If(s, ""), "(?:^|,\s*)CN=(""[^""]+""|[^,]+)")
        Return If(m.Success, m.Groups(1).Value.Trim().Trim(""""c), If(s, ""))
    End Function

    ''' <summary>Store apps of this account that have a Start menu entry and can be removed.</summary>
    Public Function LoadStoreApps() As List(Of InstalledProgram)
        Dim l As New List(Of InstalledProgram)
        Dim json As String = RunPowerShell(
            "$n=@{}; Get-StartApps | ForEach-Object { $i=$_.AppID.IndexOf('!'); if($i -gt 0 -and -not $n.ContainsKey($_.AppID.Substring(0,$i))){ $n[$_.AppID.Substring(0,$i)]=$_.Name } };" &
            "$l=@(Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage -and -not $_.NonRemovable -and $_.SignatureKind -ne 'System' -and $n.ContainsKey($_.PackageFamilyName) } | ForEach-Object {" &
            "[pscustomobject]@{Full=$_.PackageFullName;Name=$n[$_.PackageFamilyName];Publisher=[string]$_.Publisher;Version=[string]$_.Version;Location=[string]$_.InstallLocation} });" &
            "ConvertTo-Json -InputObject $l -Compress")
        For Each e In JsonItems(json)
            Dim name As String = Str(e, "Name").Trim()
            If name = "" Then Continue For
            Dim p As New InstalledProgram With {
                .Kind = ProgramKind.StoreApp, .Name = name, .Publisher = PublisherFromCertificate(Str(e, "Publisher")),
                .Version = Str(e, "Version"), .InstallLocation = Str(e, "Location"), .PackageFullName = Str(e, "Full"), .Hive = "", .KeyPath = ""}
            Try
                If p.InstallLocation <> "" AndAlso Directory.Exists(p.InstallLocation) Then
                    p.InstallDate = Directory.GetCreationTime(p.InstallLocation).Date
                    p.DisplayIcon = StoreLogo(p.InstallLocation)
                End If
            Catch
            End Try
            l.Add(p)
        Next
        Return l
    End Function

    ''' <summary>The picture file of a Store app's logo (the manifest names "Assets\StoreLogo.png"; the file on disk has a scale in its name).</summary>
    Public Function StoreLogo(folder As String) As String
        Try
            Dim manifest As String = Path.Combine(folder, "AppxManifest.xml")
            If Not File.Exists(manifest) Then Return ""
            Dim x = XDocument.Load(manifest)
            Dim logo As String = x.Descendants().Where(Function(el) el.Name.LocalName = "Logo").Select(Function(el) el.Value).FirstOrDefault()
            ' a tile picture looks better than the small store logo when there is one
            Dim square As String = x.Descendants().Where(Function(el) el.Name.LocalName = "VisualElements").
                                   Select(Function(el) If(el.Attribute("Square44x44Logo")?.Value, "")).FirstOrDefault()
            For Each rel In {square, logo}
                If String.IsNullOrEmpty(rel) Then Continue For
                Dim full As String = Path.Combine(folder, rel.Replace("/"c, "\"c))
                If File.Exists(full) Then Return full
                Dim dir As String = Path.GetDirectoryName(full)
                If Not Directory.Exists(dir) Then Continue For
                Dim baseName As String = Path.GetFileNameWithoutExtension(full)
                Dim ext As String = Path.GetExtension(full)
                Dim candidates = Directory.GetFiles(dir, baseName & "*" & ext)
                If candidates.Length = 0 Then Continue For
                ' prefer the plain 32/48 px target sizes, then scale-100, else the first
                Dim pick = candidates.FirstOrDefault(Function(c) c.Contains("targetsize-32", StringComparison.OrdinalIgnoreCase) AndAlso Not c.Contains("altform", StringComparison.OrdinalIgnoreCase))
                If pick Is Nothing Then pick = candidates.FirstOrDefault(Function(c) c.Contains("targetsize-48", StringComparison.OrdinalIgnoreCase) AndAlso Not c.Contains("altform", StringComparison.OrdinalIgnoreCase))
                If pick Is Nothing Then pick = candidates.FirstOrDefault(Function(c) c.Contains("scale-100", StringComparison.OrdinalIgnoreCase))
                Return If(pick, candidates(0))
            Next
        Catch
        End Try
        Return ""
    End Function

    ' ---------- Windows updates ----------

    Public Function LoadHotfixes() As List(Of InstalledProgram)
        Dim l As New List(Of InstalledProgram)
        Dim json As String = RunPowerShell(
            "$l=@(Get-HotFix | ForEach-Object { [pscustomobject]@{Id=[string]$_.HotFixID;Desc=[string]$_.Description;" &
            "On=$(if($_.InstalledOn){$_.InstalledOn.ToString('yyyyMMdd')}else{''})} }); ConvertTo-Json -InputObject $l -Compress")
        For Each e In JsonItems(json)
            Dim id As String = Str(e, "Id").Trim()
            If Not Regex.IsMatch(id, "^KB\d+$", RegexOptions.IgnoreCase) Then Continue For
            Dim desc As String = Str(e, "Desc").Trim()
            l.Add(New InstalledProgram With {
                .Kind = ProgramKind.Update, .HotfixId = id.ToUpperInvariant(), .Name = If(desc <> "", desc & " (" & id & ")", id),
                .Publisher = "Microsoft Corporation", .InstallDate = ParseInstallDate(Str(e, "On")), .Hive = "", .KeyPath = ""})
        Next
        Return l
    End Function

    ' ---------- last used ----------

    ''' <summary>When each program last ran, by .exe name, from the files Windows keeps in C:\Windows\Prefetch ("NAME.EXE-1A2B3C4D.pf").</summary>
    Public Function PrefetchTimes() As Dictionary(Of String, Date)
        Dim d As New Dictionary(Of String, Date)(StringComparer.OrdinalIgnoreCase)
        Dim folder As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch")
        If Not Directory.Exists(folder) Then Return d
        For Each f In New DirectoryInfo(folder).EnumerateFiles("*.pf")
            Dim n As String = f.Name
            Dim dash As Integer = n.LastIndexOf("-"c)
            If dash <= 0 Then Continue For
            Dim exe As String = n.Substring(0, dash)
            Dim prev As Date
            If Not d.TryGetValue(exe, prev) OrElse f.LastWriteTime > prev Then d(exe) = f.LastWriteTime
        Next
        Return d
    End Function

    ''' <summary>The .exe files of a program: its icon file and the ones in its install folder (two levels deep, at most 200).</summary>
    Public Function ProgramExes(p As InstalledProgram) As List(Of String)
        Dim l As New List(Of String)
        Dim icon As String = IconFile(p.DisplayIcon)
        If icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then l.Add(Path.GetFileName(icon))
        If p.Kind = ProgramKind.Program AndAlso p.InstallLocation <> "" AndAlso Not IsSharedFolder(p.InstallLocation) Then
            Try
                If Directory.Exists(p.InstallLocation) Then
                    Dim opts As New EnumerationOptions With {.RecurseSubdirectories = True, .MaxRecursionDepth = 2, .IgnoreInaccessible = True,
                                                             .AttributesToSkip = FileAttributes.ReparsePoint}
                    For Each f In Directory.EnumerateFiles(p.InstallLocation, "*.exe", opts).Take(200)
                        l.Add(Path.GetFileName(f))
                    Next
                End If
            Catch
            End Try
        End If
        ' uninstallers do not count as using the program
        Return l.Where(Function(x) Not Regex.IsMatch(x, "^(unins|uninst|uninstall|au_|un_)", RegexOptions.IgnoreCase)).
                 Distinct(StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    Public Sub ApplyLastUsed(programs As IEnumerable(Of InstalledProgram), times As Dictionary(Of String, Date))
        If times.Count = 0 Then Return
        For Each p In programs
            If p.Kind <> ProgramKind.Program Then Continue For
            Dim best As Date? = Nothing
            For Each exe In ProgramExes(p)
                Dim t As Date
                If times.TryGetValue(exe, t) AndAlso (Not best.HasValue OrElse t > best.Value) Then best = t
            Next
            p.LastUsed = best
        Next
    End Sub

    ''' <summary>"\"C:\\x\\app.exe\",0" -> "C:\\x\\app.exe".</summary>
    Public Function IconFile(displayIcon As String) As String
        Dim s As String = If(displayIcon, "").Trim()
        If s = "" Then Return ""
        If s.StartsWith("""") Then
            Dim e As Integer = s.IndexOf(""""c, 1)
            If e > 0 Then Return s.Substring(1, e - 1)
        End If
        Dim comma As Integer = s.LastIndexOf(","c)
        If comma > 2 AndAlso Regex.IsMatch(s.Substring(comma + 1).Trim(), "^-?\d+$") Then s = s.Substring(0, comma)
        Return s.Trim().Trim(""""c)
    End Function

    ''' <summary>The icon number after the comma ("app.exe,2" -> 2; negative numbers are resource ids).</summary>
    Public Function IconIndex(displayIcon As String) As Integer
        Dim m = Regex.Match(If(displayIcon, ""), ",\s*(-?\d+)\s*$")
        Return If(m.Success, CInt(m.Groups(1).Value), 0)
    End Function

    ''' <summary>
    ''' A folder that holds more than one program (a drive, Program Files, Windows, the profile and AppData folders):
    ''' a program that names one of these as its location is not measured or searched there.
    ''' </summary>
    Public Function IsSharedFolder(folder As String) As Boolean
        Dim full As String
        Try
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))
        Catch
            Return True
        End Try
        Dim root As String = Path.GetPathRoot(full)
        If String.IsNullOrEmpty(root) OrElse Path.TrimEndingDirectorySeparator(root).Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
        Dim win As String = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
        If win <> "" AndAlso (full.Equals(win, StringComparison.OrdinalIgnoreCase) OrElse full.StartsWith(win & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) Then Return True
        For Each sf In {Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles,
                        Environment.SpecialFolder.CommonProgramFilesX86, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile,
                        Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.Programs,
                        Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop}
            Dim f As String = Environment.GetFolderPath(sf)
            If f <> "" AndAlso Path.TrimEndingDirectorySeparator(f).Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Dim local As String = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        If local <> "" AndAlso Path.Combine(local, "Programs").Equals(full, StringComparison.OrdinalIgnoreCase) Then Return True
        Return False
    End Function

    ''' <summary>Programs that did not report a size are measured from their install folder (only when it is the program's own folder).</summary>
    Public Function CanMeasure(p As InstalledProgram) As Boolean
        If p.SizeBytes > 0 OrElse p.InstallLocation = "" Then Return False
        If p.Kind <> ProgramKind.Program AndAlso p.Kind <> ProgramKind.StoreApp Then Return False
        Try
            If Not Path.IsPathRooted(p.InstallLocation) OrElse IsSharedFolder(p.InstallLocation) Then Return False
            Return Directory.Exists(p.InstallLocation)
        Catch
            Return False
        End Try
    End Function
    ''' <summary>Removes a broken entry from the list (the registry key is backed up as a .reg file first).</summary>
    Public Sub RemoveEntry(p As InstalledProgram)
        If p.KeyPath = "" OrElse p.Hive = "" Then Throw New InvalidOperationException(Lang.Tr("This entry cannot be removed from the list."))
        BackupAndDeleteKey(p.Hive & "\" & p.KeyPath)
    End Sub

    Private Function UninstallStoreApp(p As InstalledProgram) As Boolean
        Log.Write("Removing Store app " & p.PackageFullName)
        RunPowerShell("Remove-AppxPackage -Package '" & p.PackageFullName.Replace("'", "''") & "'", 600000)
        Return Not StillInstalled(p)
    End Function

    Private Function UninstallHotfix(p As InstalledProgram, ct As CancellationToken) As Boolean
        Dim kb As String = Regex.Match(p.HotfixId, "\d+").Value
        Log.Write("Uninstalling update " & p.HotfixId)
        Using proc = Process.Start(New ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wusa.exe"), "/uninstall /kb:" & kb) With {.UseShellExecute = False})
            While Not proc.WaitForExit(500)
                ct.ThrowIfCancellationRequested()
            End While
        End Using
        Return Not StillInstalled(p)
    End Function

    Private Function StillInstalledSpecial(p As InstalledProgram, ByRef installed As Boolean) As Boolean
        If p.Kind = ProgramKind.StoreApp AndAlso p.PackageFullName <> "" Then
            installed = RunPowerShell("@(Get-AppxPackage | Where-Object { $_.PackageFullName -eq '" & p.PackageFullName.Replace("'", "''") & "' }).Count").Trim() <> "0"
            Return True
        End If
        If p.HotfixId <> "" Then
            installed = RunPowerShell("@(Get-HotFix -Id '" & p.HotfixId & "').Count").Trim() <> "0"
            Return True
        End If
        Return False
    End Function
End Module
