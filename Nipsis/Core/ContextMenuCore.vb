Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

''' <summary>One right-click menu entry: a command ("verb") or a shell extension ("handler").</summary>
Public Class ContextEntry
    Public Property Name As String = ""
    ''' <summary>"Files", "Folders", "Folder background", "Drives" (English, shown through Tr).</summary>
    Public Property Scope As String = ""
    Public Property IsHandler As Boolean
    ''' <summary>Key under HKEY_CLASSES_ROOT, e.g. "*\shell\VSCode".</summary>
    Public Property KeyPath As String = ""
    Public Property Clsid As String = ""
    ''' <summary>The command (verbs) or the DLL (handlers).</summary>
    Public Property Target As String = ""
    Public Property Enabled As Boolean = True
    ''' <summary>Part of Windows itself (hidden unless asked for).</summary>
    Public Property IsWindows As Boolean
End Class

''' <summary>
''' Lists and switches right-click menu entries in a way that can always be undone: commands get a "LegacyDisable"
''' value, shell extensions are added to Windows' "Blocked" list. Nothing is deleted.
''' </summary>
Public Module ContextMenuCore

    Private Const BlockedKey As String = "Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked"

    Private ReadOnly Scopes As String(,) = {
        {"*", "Files"}, {"AllFilesystemObjects", "Files"}, {"Directory", "Folders"}, {"Folder", "Folders"},
        {"Directory\Background", "Folder background"}, {"Drive", "Drives"}}

    ''' <summary>Built-in commands every Windows has; they are not listed.</summary>
    Private ReadOnly BuiltInVerbs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "open", "opennewwindow", "opennewtab", "opennewprocess", "explore", "edit", "print", "printto", "runas",
        "runasuser", "find", "cmd", "powershell", "pintohome", "pintostartscreen", "properties", "openas", "play",
        "Powershell", "UpdateEncryptionSettings", "UpdateEncryptionSettingsWork", "Windows.Terminal", "fax"}

    Private ReadOnly ClsidRegex As New Regex("^\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}$")

    Public Function IsClsid(s As String) As Boolean
        Return s IsNot Nothing AndAlso ClsidRegex.IsMatch(s.Trim())
    End Function

    ''' <summary>"&amp;Open with Code" -> "Open with Code" ("&amp;&amp;" stays one "&amp;").</summary>
    Public Function CleanMenuText(s As String) As String
        If String.IsNullOrEmpty(s) Then Return ""
        Return s.Replace("&&", ChrW(1)).Replace("&", "").Replace(ChrW(1), "&").Trim()
    End Function

    <DllImport("shlwapi.dll", CharSet:=CharSet.Unicode)>
    Private Function SHLoadIndirectString(pszSource As String, pszOutBuf As StringBuilder, cchOutBuf As Integer, ppvReserved As IntPtr) As Integer
    End Function

    ''' <summary>Resolves "@shell32.dll,-8506" style names; other text is returned as is.</summary>
    Private Function ResolveText(s As String) As String
        If String.IsNullOrEmpty(s) OrElse Not s.StartsWith("@") Then Return s
        Try
            Dim sb As New StringBuilder(512)
            If SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero) = 0 Then Return sb.ToString()
        Catch
        End Try
        Return ""
    End Function

    Public Function LoadAll() As List(Of ContextEntry)
        Dim l As New List(Of ContextEntry)
        If Not OperatingSystem.IsWindows() Then Return l
        Dim blocked As HashSet(Of String) = BlockedList()
        Dim seenHandlers As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For i As Integer = 0 To Scopes.GetLength(0) - 1
            ReadVerbs(Scopes(i, 0), Scopes(i, 1), l)
            ReadHandlers(Scopes(i, 0), Scopes(i, 1), blocked, seenHandlers, l)
        Next
        Return l
    End Function

    Private Sub ReadVerbs(type As String, scope As String, l As List(Of ContextEntry))
        Try
            Using shell = Registry.ClassesRoot.OpenSubKey(type & "\shell")
                If shell Is Nothing Then Return
                For Each verb In shell.GetSubKeyNames()
                    If BuiltInVerbs.Contains(verb) Then Continue For
                    Using k = shell.OpenSubKey(verb)
                        If k Is Nothing Then Continue For
                        If k.GetValue("ProgrammaticAccessOnly") IsNot Nothing Then Continue For
                        Dim name As String = ResolveText(TryCast(k.GetValue("MUIVerb"), String))
                        If String.IsNullOrEmpty(name) Then name = ResolveText(TryCast(k.GetValue(""), String))
                        If String.IsNullOrEmpty(name) Then name = verb
                        Dim cmd As String = ""
                        Using c = k.OpenSubKey("command")
                            If c IsNot Nothing Then cmd = If(TryCast(c.GetValue(""), String), "")
                        End Using
                        If cmd = "" AndAlso k.GetValue("SubCommands") Is Nothing AndAlso k.GetValue("ExtendedSubCommandsKey") Is Nothing _
                           AndAlso k.OpenSubKey("shell") Is Nothing Then
                            ' a verb run by a COM object (DelegateExecute) or an empty key: still listed if it has a name
                            If k.GetValue("DelegateExecute") Is Nothing AndAlso k.OpenSubKey("DropTarget") Is Nothing Then Continue For
                        End If
                        l.Add(New ContextEntry With {.Name = CleanMenuText(name), .Scope = scope, .KeyPath = type & "\shell\" & verb,
                              .Target = cmd, .Enabled = k.GetValue("LegacyDisable") Is Nothing,
                              .IsWindows = IsWindowsFile(StartupCore.ParseCommandPath(cmd))})
                    End Using
                Next
            End Using
        Catch ex As Exception
            Log.Write("Could not read the " & type & " menu commands", ex)
        End Try
    End Sub

    Private Sub ReadHandlers(type As String, scope As String, blocked As HashSet(Of String), seen As HashSet(Of String), l As List(Of ContextEntry))
        Try
            Using hk = Registry.ClassesRoot.OpenSubKey(type & "\shellex\ContextMenuHandlers")
                If hk Is Nothing Then Return
                For Each n In hk.GetSubKeyNames()
                    Dim clsid As String = ""
                    Using k = hk.OpenSubKey(n)
                        If k IsNot Nothing Then clsid = If(TryCast(k.GetValue(""), String), "").Trim()
                    End Using
                    If Not IsClsid(clsid) AndAlso IsClsid(n) Then clsid = n
                    If Not IsClsid(clsid) Then Continue For
                    If Not seen.Add(scope & "|" & clsid) Then Continue For
                    Dim dll As String = ""
                    Dim name As String = If(IsClsid(n), "", n)
                    Try
                        Using c = Registry.ClassesRoot.OpenSubKey("CLSID\" & clsid)
                            If c IsNot Nothing Then
                                If name = "" Then name = If(TryCast(c.GetValue(""), String), "")
                                Using s = c.OpenSubKey("InprocServer32")
                                    If s IsNot Nothing Then dll = Environment.ExpandEnvironmentVariables(If(TryCast(s.GetValue(""), String), ""))
                                End Using
                            End If
                        End Using
                    Catch
                    End Try
                    If name = "" Then name = clsid
                    l.Add(New ContextEntry With {.Name = name, .Scope = scope, .IsHandler = True, .Clsid = clsid,
                          .KeyPath = type & "\shellex\ContextMenuHandlers\" & n, .Target = dll,
                          .Enabled = Not blocked.Contains(clsid), .IsWindows = IsWindowsFile(dll)})
                Next
            End Using
        Catch ex As Exception
            Log.Write("Could not read the " & type & " shell extensions", ex)
        End Try
    End Sub

    ''' <summary>A file in the Windows folder that Microsoft made.</summary>
    Private Function IsWindowsFile(p As String) As Boolean
        If String.IsNullOrEmpty(p) Then Return False
        Try
            Dim full As String = p
            If Not Path.IsPathRooted(full) Then full = Path.Combine(Environment.SystemDirectory, full)
            Dim win As String = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            If Not full.StartsWith(win, StringComparison.OrdinalIgnoreCase) Then Return False
            If Not File.Exists(full) Then Return True
            Return If(FileVersionInfo.GetVersionInfo(full).CompanyName, "").Contains("Microsoft")
        Catch
            Return False
        End Try
    End Function

    Private Function BlockedList() As HashSet(Of String)
        Dim h As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each root In {Registry.LocalMachine, Registry.CurrentUser}
            Try
                Using k = root.OpenSubKey(BlockedKey)
                    If k IsNot Nothing Then
                        For Each v In k.GetValueNames()
                            h.Add(v.Trim())
                        Next
                    End If
                End Using
            Catch
            End Try
        Next
        Return h
    End Function

    ''' <summary>Turns an entry on or off. Shell extensions take effect after Explorer restarts.</summary>
    Public Sub SetEnabled(e As ContextEntry, enabled As Boolean)
        If e.IsHandler Then
            Using k = Registry.LocalMachine.CreateSubKey(BlockedKey, True)
                If enabled Then k.DeleteValue(e.Clsid, False) Else k.SetValue(e.Clsid, e.Name)
            End Using
            If enabled Then
                Try
                    Using k = Registry.CurrentUser.OpenSubKey(BlockedKey, True)
                        k?.DeleteValue(e.Clsid, False)
                    End Using
                Catch
                End Try
            End If
        Else
            Using k = Registry.ClassesRoot.OpenSubKey(e.KeyPath, True)
                If k Is Nothing Then Throw New InvalidOperationException(Lang.Tr("This entry no longer exists."))
                If enabled Then k.DeleteValue("LegacyDisable", False) Else k.SetValue("LegacyDisable", "")
            End Using
        End If
        e.Enabled = enabled
        Log.Write("Context menu entry " & If(enabled, "enabled: ", "disabled: ") & e.Name & " (" & e.KeyPath & ")")
    End Sub

    ''' <summary>Restarts Explorer so blocked or unblocked shell extensions take effect.</summary>
    Public Sub RestartExplorer()
        For Each p In Process.GetProcessesByName("explorer")
            Try
                p.Kill()
                p.WaitForExit(5000)
            Catch
            End Try
            p.Dispose()
        Next
        ' Windows starts Explorer again by itself (as the normal user, not as administrator); only if it doesn't
        ' within a few seconds is it started from here
        For i As Integer = 1 To 16
            Threading.Thread.Sleep(250)
            If Process.GetProcessesByName("explorer").Length > 0 Then Return
        Next
        If Process.GetProcessesByName("explorer").Length = 0 Then
            Process.Start(New ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) With {.UseShellExecute = True})
        End If
    End Sub
End Module
