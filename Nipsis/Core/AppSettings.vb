Imports System.Linq
Imports System.Collections.Generic
Imports System.IO
Imports System.Text.Json

''' <summary>Settings, saved as %AppData%\Nipsis\settings.json only when something changes.</summary>
''' <summary>A folder or file the user added to the Disk Cleaner, with what to delete in it.</summary>
Public Class CustomCleanEntry
    ''' <summary>Keeps the tick (and the item) the same when the entry is edited.</summary>
    Public Property Id As String = "custom:" & Guid.NewGuid().ToString("N")
    Public Property Name As String = ""
    Public Property Path As String = ""
    Public Property IsFile As Boolean
    ''' <summary>File name patterns to delete, separated by | (e.g. "*.tmp|*.log"); "*.*" = all.</summary>
    Public Property Include As String = "*.*"
    ''' <summary>File name patterns to keep, separated by |.</summary>
    Public Property Exclude As String = ""
    ''' <summary>0 = this folder and its subfolders, 1 = only this folder, 2 = only the subfolders.</summary>
    Public Property Scope As Integer
    ''' <summary>Only files not changed for this many days (0 = any age).</summary>
    Public Property OlderThanDays As Integer
    Public Property DeleteEmptyFolders As Boolean
    ''' <summary>Send the files to the Recycle Bin instead of deleting them.</summary>
    Public Property UseRecycleBin As Boolean
End Class

Public Class AppSettings
    ''' <summary>"" = follow Windows, "en", "el".</summary>
    Public Property Language As String = ""
    ''' <summary>0 = follow Windows, 1 = light, 2 = dark.</summary>
    Public Property Theme As Integer = 0
    Public Property CheckForUpdates As Boolean = True
    ''' <summary>winget ids that are never updated by Nipsis.</summary>
    ''' <summary>Software Update leaves Microsoft programs out of the list (they can be shown).</summary>
    Public Property UpdatesHideMicrosoft As Boolean = True
    Public Property WingetIgnored As New List(Of String)
    ''' <summary>winget id -> a version to skip (offered again when a newer one comes out).</summary>
    Public Property WingetSkipped As New Dictionary(Of String, String)
    ''' <summary>Uninstall Manager hides Windows updates and system components.</summary>
    Public Property UninstallHideSystem As Boolean = True
    ''' <summary>Startup Manager hides entries made by Microsoft.</summary>
    Public Property StartupHideMicrosoft As Boolean = True
    ''' <summary>The start type a service had before Nipsis disabled it ("auto", "delayed-auto", "demand"), by service name.</summary>
    Public Property ServiceStartBackup As New Dictionary(Of String, String)
    ''' <summary>Ids of the cleaner items that are not ticked.</summary>
    Public Property CleanerUnchecked As New List(Of String)
    ''' <summary>Folders and files the user added to the Disk Cleaner (before 1.5.0: paths only; moved to CustomCleanEntries).</summary>
    Public Property CustomCleanPaths As New List(Of String)
    ''' <summary>The user's own Disk Cleaner items, with their filters.</summary>
    Public Property CustomCleanEntries As New List(Of CustomCleanEntry)
    ''' <summary>Smallest file the duplicate finder looks at, in KB.</summary>
    Public Property DuplicateMinKB As Integer = 1
    ''' <summary>Folders the duplicate finder searches; Nothing = not chosen yet (Pictures, Documents, Downloads).</summary>
    Public Property DuplicateFolders As List(Of String)
    ''' <summary>Folders the duplicate finder skips.</summary>
    Public Property DuplicateExclude As New List(Of String)
    ''' <summary>The duplicate finder also searches every subfolder of the chosen folders.</summary>
    Public Property DuplicateSubfolders As Boolean = True
    ''' <summary>The duplicate finder looks for similar pictures instead of identical files.</summary>
    Public Property DuplicateSimilar As Boolean
    Public Property DuplicateSimilarLevel As Integer = 1
    Public Property DuplicateSameName As Boolean
    Public Property DuplicateSameSize As Boolean
    Public Property DuplicateSameTime As Boolean
    Public Property DuplicateSameContent As Boolean = True
    ''' <summary>False = every file; True = only the chosen types.</summary>
    Public Property DuplicateOnlyTypes As Boolean
    ''' <summary>Names of the chosen DuplicateCore.FileTypeGroups.</summary>
    Public Property DuplicateTypeGroups As New List(Of String) From {"Pictures", "Music", "Videos"}
    ''' <summary>More extensions typed by the user, e.g. "*.cbz; *.mobi".</summary>
    Public Property DuplicateOtherTypes As String = ""

    ''' <summary>The duplicate finder's options as chosen in its Options window.</summary>
    Public Function DuplicateOptions() As DuplicateOptions
        Dim o As New DuplicateOptions With {.SameName = DuplicateSameName, .SameSize = DuplicateSameSize, .SameTime = DuplicateSameTime,
                                            .SameContent = DuplicateSameContent, .MinBytes = DuplicateMinKB * 1024L,
                                            .ExcludeFolders = New List(Of String)(DuplicateExclude),
                                            .IncludeSubfolders = DuplicateSubfolders,
                                            .SimilarPictures = DuplicateSimilar, .SimilarLevel = Math.Clamp(DuplicateSimilarLevel, 0, 2)}
        If DuplicateOnlyTypes Then
            For Each g In DuplicateCore.FileTypeGroups
                If DuplicateTypeGroups.Contains(g.Name) Then
                    For Each e In DuplicateCore.ParseExtensions(g.Extensions)
                        o.Extensions.Add(e)
                    Next
                End If
            Next
            For Each e In DuplicateCore.ParseExtensions(DuplicateOtherTypes)
                o.Extensions.Add(e)
            Next
        End If
        Return o
    End Function

    Private Shared _current As AppSettings
    Private Shared ReadOnly Json As New JsonSerializerOptions With {.WriteIndented = True}

    ''' <summary>Used by the tests to keep their files out of the real profile.</summary>
    Public Shared Property FolderOverride As String = Nothing

    Public Shared Function DataFolder() As String
        If Not String.IsNullOrEmpty(FolderOverride) Then Return FolderOverride
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nipsis")
    End Function

    Private Shared Function FilePath() As String
        Return Path.Combine(DataFolder(), "settings.json")
    End Function

    Public Shared ReadOnly Property Current As AppSettings
        Get
            If _current Is Nothing Then _current = Load()
            Return _current
        End Get
    End Property

    Public Shared Function Load() As AppSettings
        Try
            If File.Exists(FilePath()) Then
                Dim s As AppSettings = JsonSerializer.Deserialize(Of AppSettings)(File.ReadAllText(FilePath()), Json)
                If s IsNot Nothing Then
                    s.Fix()
                    Return s
                End If
            End If
        Catch ex As Exception
            Log.Write("Could not read settings.json, using defaults", ex)
        End Try
        Return New AppSettings()
    End Function

    Friend Sub Fix()
        If CleanerUnchecked Is Nothing Then CleanerUnchecked = New List(Of String)
        If CustomCleanPaths Is Nothing Then CustomCleanPaths = New List(Of String)
        If CustomCleanEntries Is Nothing Then CustomCleanEntries = New List(Of CustomCleanEntry)
        ' items added before 1.5.0 were just paths: they become entries that clean everything in them, as before
        If CustomCleanPaths.Count > 0 Then
            For Each p In CustomCleanPaths
                If Not CustomCleanEntries.Any(Function(x) x.Path.Equals(p, StringComparison.OrdinalIgnoreCase)) Then
                    CustomCleanEntries.Add(New CustomCleanEntry With {.Id = "custom:" & p, .Path = p, .Name = IO.Path.GetFileName(p),
                                                                      .IsFile = IO.File.Exists(p), .DeleteEmptyFolders = True})
                End If
            Next
            CustomCleanPaths.Clear()
        End If
        CustomCleanEntries.RemoveAll(Function(x) x Is Nothing OrElse String.IsNullOrWhiteSpace(x.Path))
        If ServiceStartBackup Is Nothing Then ServiceStartBackup = New Dictionary(Of String, String)
        If WingetIgnored Is Nothing Then WingetIgnored = New List(Of String)
        If WingetSkipped Is Nothing Then WingetSkipped = New Dictionary(Of String, String)
        Theme = Math.Clamp(Theme, 0, 2)
        DuplicateMinKB = Math.Clamp(DuplicateMinKB, 0, 1024 * 1024)
        If DuplicateExclude Is Nothing Then DuplicateExclude = New List(Of String)
        If DuplicateTypeGroups Is Nothing Then DuplicateTypeGroups = New List(Of String)
        If DuplicateOtherTypes Is Nothing Then DuplicateOtherTypes = ""
        If Not (DuplicateSameName OrElse DuplicateSameSize OrElse DuplicateSameTime OrElse DuplicateSameContent OrElse DuplicateSimilar) Then DuplicateSameContent = True
        If Language Is Nothing Then Language = ""
    End Sub

    ''' <summary>Saves every setting of Nipsis to a backup file the user chose.</summary>
    Public Sub ExportTo(target As String)
        Fix()
        Dim root As New Dictionary(Of String, Object) From {
            {"App", "Nipsis"}, {"Version", GetType(AppSettings).Assembly.GetName().Version.ToString(3)},
            {"Exported", DateTime.Now.ToString("yyyy-MM-dd HH:mm")}, {"Settings", Me}}
        File.WriteAllText(target, JsonSerializer.Serialize(root, Json))
    End Sub

    ''' <summary>
    ''' Reads a backup made by ExportTo (or a plain settings.json). Throws InvalidDataException when the file is not
    ''' a Nipsis settings backup.
    ''' </summary>
    Public Shared Function ImportFrom(source As String) As AppSettings
        Dim text As String = File.ReadAllText(source)
        Dim s As AppSettings = Nothing
        Try
            Using doc = JsonDocument.Parse(text)
                Dim r = doc.RootElement
                If r.ValueKind <> JsonValueKind.Object Then Throw New InvalidDataException()
                Dim inner As JsonElement
                If r.TryGetProperty("Settings", inner) AndAlso inner.ValueKind = JsonValueKind.Object Then
                    Dim app As JsonElement
                    If Not r.TryGetProperty("App", app) OrElse app.GetString() <> "Nipsis" Then Throw New InvalidDataException()
                    s = inner.Deserialize(Of AppSettings)(Json)
                ElseIf r.TryGetProperty("Theme", inner) AndAlso r.TryGetProperty("CleanerUnchecked", inner) Then
                    s = r.Deserialize(Of AppSettings)(Json)
                End If
            End Using
        Catch ex As JsonException
            Throw New InvalidDataException("Not a Nipsis settings file.", ex)
        End Try
        If s Is Nothing Then Throw New InvalidDataException("Not a Nipsis settings file.")
        s.Fix()
        Return s
    End Function

    ''' <summary>Makes imported settings the current ones and saves them.</summary>
    Public Shared Sub ReplaceCurrent(s As AppSettings)
        _current = s
        s.Save()
    End Sub

    ''' <summary>Writes the file only when its content really changed (no needless disk writes).</summary>
    Public Sub Save()
        Try
            Fix()
            Directory.CreateDirectory(DataFolder())
            Dim text As String = JsonSerializer.Serialize(Me, Json)
            If File.Exists(FilePath()) AndAlso File.ReadAllText(FilePath()) = text Then Return
            Dim tmp As String = FilePath() & ".tmp"
            File.WriteAllText(tmp, text)
            File.Move(tmp, FilePath(), True)
        Catch ex As Exception
            Log.Write("Could not save settings.json", ex)
        End Try
    End Sub
End Class
