Imports System.Collections.Generic
Imports System.IO
Imports System.Text.Json

''' <summary>Settings, saved as %AppData%\Nipsis\settings.json only when something changes.</summary>
Public Class AppSettings
    ''' <summary>"" = follow Windows, "en", "el".</summary>
    Public Property Language As String = ""
    ''' <summary>0 = follow Windows, 1 = light, 2 = dark.</summary>
    Public Property Theme As Integer = 0
    Public Property CheckForUpdates As Boolean = True
    ''' <summary>winget ids that are never updated by Nipsis.</summary>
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
    ''' <summary>Folders and files the user added to the Disk Cleaner.</summary>
    Public Property CustomCleanPaths As New List(Of String)
    ''' <summary>Smallest file the duplicate finder looks at, in KB.</summary>
    Public Property DuplicateMinKB As Integer = 1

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

    Private Sub Fix()
        If CleanerUnchecked Is Nothing Then CleanerUnchecked = New List(Of String)
        If CustomCleanPaths Is Nothing Then CustomCleanPaths = New List(Of String)
        If ServiceStartBackup Is Nothing Then ServiceStartBackup = New Dictionary(Of String, String)
        If WingetIgnored Is Nothing Then WingetIgnored = New List(Of String)
        If WingetSkipped Is Nothing Then WingetSkipped = New Dictionary(Of String, String)
        Theme = Math.Clamp(Theme, 0, 2)
        DuplicateMinKB = Math.Clamp(DuplicateMinKB, 0, 1024 * 1024)
        If Language Is Nothing Then Language = ""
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
