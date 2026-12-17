Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

Public Enum StartupKind
    Program = 0
    Task = 1
    Service = 2
End Enum

''' <summary>Something Windows starts by itself: a program (Run key or Startup folder), a scheduled task or a service.</summary>
Public Class StartupItem
    Public Property Kind As StartupKind = StartupKind.Program
    ''' <summary>Made by Microsoft (hidden unless asked for).</summary>
    Public Property IsMicrosoft As Boolean
    ''' <summary>Scheduled tasks: the full task path, e.g. "\Vendor\Updater".</summary>
    Public Property TaskPath As String = ""
    ''' <summary>Services: the service's short name.</summary>
    Public Property ServiceName As String = ""
    ''' <summary>Services: "auto", "delayed-auto" or "disabled".</summary>
    Public Property StartType As String = ""
    ''' <summary>Services: a DLL that holds the service's code (shared svchost services), used for the publisher.</summary>
    Public Property ServiceDll As String = ""
    Public Property Name As String = ""
    Public Property Command As String = ""
    Public Property ExePath As String = ""
    ''' <summary>"Registry (this user)", "Registry (all users)", "Startup folder (this user)"... (English, shown through Tr).</summary>
    Public Property Source As String = ""
    Public Property Enabled As Boolean = True
    Public Property Publisher As String = ""
    Public Property FileMissing As Boolean
    ''' <summary>True for HKLM entries and the all-users Startup folder.</summary>
    Public Property AllUsers As Boolean
    ''' <summary>Run key path (registry items) or the folder (Startup folder items).</summary>
    Public Property Location As String = ""
    Public Property IsFolderItem As Boolean
    ''' <summary>The StartupApproved subkey that holds the on/off switch, as Task Manager uses it.</summary>
    Public Property ApprovedSubkey As String = ""
    ''' <summary>Value name in the Run key and in StartupApproved (for folder items: the file name).</summary>
    Public Property ValueName As String = ""
End Class

''' <summary>
''' Reads and switches startup programs exactly like Task Manager's Startup tab does (the StartupApproved keys), so
''' a disabled program can always be enabled again, here or in Task Manager.
''' </summary>
Partial Public Module StartupCore

    Private Const RunKey As String = "Software\Microsoft\Windows\CurrentVersion\Run"
    Private Const RunKey32 As String = "Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
    Private Const Approved As String = "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\"

    Private ReadOnly ExeRegex As New Regex("^(.+?\.(exe|com|bat|cmd|vbs|js|lnk|scr|ps1|msc))(?=\s|$)", RegexOptions.IgnoreCase)

    ''' <summary>The program file in a command line: quoted path, or the part up to ".exe" (paths with spaces).</summary>
    Public Function ParseCommandPath(command As String) As String
        Dim c As String = Environment.ExpandEnvironmentVariables(If(command, "")).Trim()
        If c = "" Then Return ""
        If c.StartsWith("""") Then
            Dim e As Integer = c.IndexOf(""""c, 1)
            Return If(e > 1, c.Substring(1, e - 1), c.Substring(1))
        End If
        Dim m As Match = ExeRegex.Match(c)
        If m.Success Then Return m.Groups(1).Value
        Dim sp As Integer = c.IndexOf(" "c)
        Return If(sp > 0, c.Substring(0, sp), c)
    End Function

    ''' <summary>StartupApproved value: an odd first byte means "disabled" (02 = on, 03 = off).</summary>
    Public Function IsDisabledValue(data As Byte()) As Boolean
        Return data IsNot Nothing AndAlso data.Length > 0 AndAlso (data(0) And 1) = 1
    End Function

    ''' <summary>The 12-byte StartupApproved value Task Manager writes (off: 03 + the time it was switched off).</summary>
    Public Function MakeApprovedValue(enabled As Boolean, Optional whenUtc As DateTime = Nothing) As Byte()
        Dim b(11) As Byte
        If enabled Then
            b(0) = 2
        Else
            b(0) = 3
            Dim t As DateTime = If(whenUtc = Nothing, DateTime.UtcNow, whenUtc)
            Array.Copy(BitConverter.GetBytes(t.ToFileTimeUtc()), 0, b, 4, 8)
        End If
        Return b
    End Function

    ' ---------- reading ----------

    Public Function LoadAll() As List(Of StartupItem)
        Dim l As New List(Of StartupItem)
        If Not OperatingSystem.IsWindows() Then Return l
        ReadRun(Registry.CurrentUser, RunKey, Approved & "Run", "Registry (this user)", False, l)
        ReadRun(Registry.LocalMachine, RunKey, Approved & "Run", "Registry (all users)", True, l)
        ReadRun(Registry.LocalMachine, RunKey32, Approved & "Run32", "Registry (all users, 32-bit)", True, l)
        ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Startup folder (this user)", False, l)
        ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Startup folder (all users)", True, l)
        ReadTasks(l)
        ReadServices(l)
        For Each it In l
            Fill(it)
            it.IsMicrosoft = it.IsMicrosoft OrElse it.Publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)
        Next
        Return l
    End Function

    Private Function Hive(allUsers As Boolean) As RegistryKey
        Return If(allUsers, Registry.LocalMachine, Registry.CurrentUser)
    End Function

    Private Function ReadApproved(allUsers As Boolean, subkey As String, valueName As String) As Byte()
        Try
            Using k = Hive(allUsers).OpenSubKey(subkey)
                If k Is Nothing Then Return Nothing
                Return TryCast(k.GetValue(valueName), Byte())
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    Private Sub ReadRun(root As RegistryKey, key As String, approvedKey As String, source As String, allUsers As Boolean, l As List(Of StartupItem))
        Try
            Using k = root.OpenSubKey(key)
                If k Is Nothing Then Return
                For Each n In k.GetValueNames()
                    If n = "" Then Continue For
                    Dim cmd As String = TryCast(k.GetValue(n, "", RegistryValueOptions.DoNotExpandEnvironmentNames), String)
                    If cmd Is Nothing Then Continue For
                    l.Add(New StartupItem With {.Name = n, .Command = cmd, .Source = source, .AllUsers = allUsers,
                          .Location = key, .ValueName = n, .ApprovedSubkey = approvedKey,
                          .Enabled = Not IsDisabledValue(ReadApproved(allUsers, approvedKey, n))})
                Next
            End Using
        Catch ex As Exception
            Log.Write("Could not read " & key, ex)
        End Try
    End Sub

    Private Sub ReadFolder(folder As String, source As String, allUsers As Boolean, l As List(Of StartupItem))
        If String.IsNullOrEmpty(folder) OrElse Not Directory.Exists(folder) Then Return
        Try
            For Each f In Directory.GetFiles(folder)
                Dim fn As String = Path.GetFileName(f)
                If fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim cmd As String = f
                If f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) Then
                    Dim info = ShortcutsCore.ReadLnk(File.ReadAllBytes(f))
                    If info IsNot Nothing AndAlso info.TargetPath <> "" Then
                        cmd = """" & info.TargetPath & """" & If(info.Arguments <> "", " " & info.Arguments, "")
                    End If
                End If
                l.Add(New StartupItem With {.Name = Path.GetFileNameWithoutExtension(f), .Command = cmd, .Source = source,
                      .AllUsers = allUsers, .Location = folder, .ValueName = fn, .IsFolderItem = True,
                      .ApprovedSubkey = Approved & "StartupFolder",
                      .Enabled = Not IsDisabledValue(ReadApproved(allUsers, Approved & "StartupFolder", fn))})
            Next
        Catch ex As Exception
            Log.Write("Could not read " & folder, ex)
        End Try
    End Sub

    Private Sub Fill(it As StartupItem)
        it.ExePath = ParseCommandPath(it.Command.Replace("\??\", ""))
        Try
            Dim p As String = it.ExePath
            ' shared services all run in svchost.exe: their own DLL says who made them
            If it.ServiceDll <> "" AndAlso Path.GetFileName(p).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase) Then p = it.ServiceDll
            If p.StartsWith("\SystemRoot\", StringComparison.OrdinalIgnoreCase) Then
                p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), p.Substring(12))
            End If
            If p <> "" AndAlso Not Path.IsPathRooted(p) Then
                Dim sys As String = Path.Combine(Environment.SystemDirectory, p)
                If File.Exists(sys) Then
                    p = sys
                ElseIf File.Exists(sys & ".exe") Then
                    p = sys & ".exe"
                End If
            End If
            If p <> "" AndAlso Path.IsPathRooted(p) Then
                If File.Exists(p) Then
                    it.ExePath = p
                    Dim vi = FileVersionInfo.GetVersionInfo(p)
                    it.Publisher = If(vi.CompanyName, "").Trim()
                Else
                    it.FileMissing = True
                End If
            End If
        Catch
        End Try
    End Sub

    ' ---------- changing ----------

    ''' <summary>Switches an item on or off (only the StartupApproved value changes; the entry itself stays).</summary>
    Public Sub SetEnabled(it As StartupItem, enabled As Boolean)
        If it.Kind = StartupKind.Task Then
            SetTaskEnabled(it, enabled)
            Return
        ElseIf it.Kind = StartupKind.Service Then
            SetServiceEnabled(it, enabled)
            Return
        End If
        Using k = Hive(it.AllUsers).CreateSubKey(it.ApprovedSubkey, True)
            k.SetValue(it.ValueName, MakeApprovedValue(enabled), RegistryValueKind.Binary)
        End Using
        it.Enabled = enabled
        Log.Write("Startup item " & If(enabled, "enabled: ", "disabled: ") & it.Name)
    End Sub

    ''' <summary>Removes the entry for good (Run value or the file in the Startup folder) and its on/off switch.</summary>
    Public Sub Delete(it As StartupItem)
        If it.Kind = StartupKind.Service Then Throw New InvalidOperationException(Lang.Tr("Services cannot be deleted here, only disabled."))
        If it.Kind = StartupKind.Task Then
            DeleteTask(it)
            Return
        End If
        If it.IsFolderItem Then
            Dim f As String = Path.Combine(it.Location, it.ValueName)
            If File.Exists(f) Then File.Delete(f)
        Else
            Using k = Hive(it.AllUsers).OpenSubKey(it.Location, True)
                k?.DeleteValue(it.ValueName, False)
            End Using
        End If
        Try
            Using k = Hive(it.AllUsers).OpenSubKey(it.ApprovedSubkey, True)
                k?.DeleteValue(it.ValueName, False)
            End Using
        Catch
        End Try
        Log.Write("Startup item deleted: " & it.Name & " = " & it.Command)
    End Sub
End Module
