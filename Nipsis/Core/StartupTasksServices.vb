Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports Microsoft.Win32

''' <summary>
''' Scheduled tasks that run at startup or sign-in, and services that start automatically.
''' Tasks are read and switched through Windows' Task Scheduler (the same switch as in Task Scheduler itself);
''' services through "sc.exe config", remembering their old start type so Enable puts it back exactly.
''' </summary>
Partial Public Module StartupCore

    Private Const TaskTriggerBoot As Integer = 8
    Private Const TaskTriggerLogon As Integer = 9
    Private Const TaskActionExec As Integer = 0
    Private Const TaskEnumHidden As Integer = 1

    ' ---------- scheduled tasks ----------

    ''' <summary>
    ''' The items of a Task Scheduler collection, read by number (1..Count). That is how the Task Scheduler API is
    ''' documented, and unlike For Each it does not depend on how .NET wraps COM enumerators.
    ''' </summary>
    Private Function ComItems(col As Object) As List(Of Object)
        Dim l As New List(Of Object)
        If col Is Nothing Then Return l
        Dim n As Integer = CInt(col.Count)
        For i As Integer = 1 To n
            l.Add(col.Item(i))
        Next
        Return l
    End Function

    Private Function TaskService() As Object
        Dim t As Type = Type.GetTypeFromProgID("Schedule.Service")
        If t Is Nothing Then Return Nothing
        Dim svc As Object = Activator.CreateInstance(t)
        svc.Connect()
        Return svc
    End Function

    Private Sub ReadTasks(l As List(Of StartupItem))
        Try
            Dim svc As Object = TaskService()
            If svc Is Nothing Then Return
            WalkTaskFolder(svc.GetFolder("\"), l, 0)
        Catch ex As Exception
            Log.Write("Could not read the scheduled tasks", ex)
        End Try
    End Sub

    Private Sub WalkTaskFolder(folder As Object, l As List(Of StartupItem), depth As Integer)
        If depth > 20 Then Return
        Try
            For Each task As Object In ComItems(folder.GetTasks(TaskEnumHidden))
                Try
                    AddTask(task, l)
                Catch
                End Try
            Next
        Catch
        End Try
        Try
            For Each subFolder As Object In ComItems(folder.GetFolders(0))
                WalkTaskFolder(subFolder, l, depth + 1)
            Next
        Catch
        End Try
    End Sub

    Private Sub AddTask(task As Object, l As List(Of StartupItem))
        Dim def As Object = task.Definition
        Dim atBoot As Boolean = False, atLogon As Boolean = False
        For Each trg As Object In ComItems(def.Triggers)
            Select Case CInt(trg.Type)
                Case TaskTriggerBoot : atBoot = True
                Case TaskTriggerLogon : atLogon = True
            End Select
        Next
        If Not atBoot AndAlso Not atLogon Then Return
        Dim exe As String = "", args As String = ""
        For Each a As Object In ComItems(def.Actions)
            If CInt(a.Type) = TaskActionExec Then
                exe = If(CStr(a.Path), "").Trim().Trim(""""c)
                args = If(CStr(a.Arguments), "")
                Exit For
            End If
        Next
        Dim taskPath As String = CStr(task.Path)
        l.Add(New StartupItem With {
            .Kind = StartupKind.Task, .Name = CStr(task.Name), .TaskPath = taskPath,
            .Command = If(exe = "", "", """" & exe & """" & If(args <> "", " " & args, "")),
            .Source = If(atBoot, "Scheduled task (at startup)", "Scheduled task (at sign-in)"),
            .Enabled = CBool(task.Enabled),
            .IsMicrosoft = taskPath.StartsWith("\Microsoft\", StringComparison.OrdinalIgnoreCase)})
    End Sub

    Private Function FindTask(it As StartupItem, ByRef folder As Object) As Object
        Dim svc As Object = TaskService()
        If svc Is Nothing Then Throw New InvalidOperationException(Lang.Tr("Task Scheduler is not available."))
        Dim cut As Integer = it.TaskPath.LastIndexOf("\"c)
        Dim folderPath As String = If(cut <= 0, "\", it.TaskPath.Substring(0, cut))
        folder = svc.GetFolder(folderPath)
        Return folder.GetTask(it.TaskPath.Substring(cut + 1))
    End Function

    Private Sub SetTaskEnabled(it As StartupItem, enabled As Boolean)
        Dim folder As Object = Nothing
        Dim task As Object = FindTask(it, folder)
        task.Enabled = enabled
        it.Enabled = enabled
        Log.Write("Scheduled task " & If(enabled, "enabled: ", "disabled: ") & it.TaskPath)
    End Sub

    Private Sub DeleteTask(it As StartupItem)
        Dim folder As Object = Nothing
        FindTask(it, folder)
        folder.DeleteTask(it.TaskPath.Substring(it.TaskPath.LastIndexOf("\"c) + 1), 0)
        Log.Write("Scheduled task deleted: " & it.TaskPath & " = " & it.Command)
    End Sub

    ' ---------- services ----------

    Private Const ServicesKey As String = "SYSTEM\CurrentControlSet\Services"

    ''' <summary>"auto", "delayed-auto", "demand" or "disabled" from the registry values Start and DelayedAutostart.</summary>
    Public Function StartTypeName(start As Integer, delayed As Boolean) As String
        Select Case start
            Case 2 : Return If(delayed, "delayed-auto", "auto")
            Case 3 : Return "demand"
            Case 4 : Return "disabled"
            Case Else : Return "boot"
        End Select
    End Function

    ''' <summary>Programs that run as services (not drivers), starting automatically or disabled.</summary>
    Private Sub ReadServices(l As List(Of StartupItem))
        Try
            Using root = Registry.LocalMachine.OpenSubKey(ServicesKey)
                If root Is Nothing Then Return
                For Each n In root.GetSubKeyNames()
                    Try
                        Using k = root.OpenSubKey(n)
                            If k Is Nothing Then Continue For
                            Dim type As Integer = CInt(If(k.GetValue("Type"), 0))
                            ' own or shared process; not drivers, not per-user service templates/copies
                            If (type And &H30) = 0 OrElse (type And &HC0) <> 0 Then Continue For
                            Dim start As Integer = CInt(If(k.GetValue("Start"), 3))
                            If start <> 2 AndAlso start <> 4 Then Continue For
                            Dim delayed As Boolean = CInt(If(k.GetValue("DelayedAutostart"), 0)) = 1
                            Dim image As String = Environment.ExpandEnvironmentVariables(If(TryCast(k.GetValue("ImagePath"), String), ""))
                            If image = "" Then Continue For
                            Dim display As String = ContextMenuCore.ResolveText(TryCast(k.GetValue("DisplayName"), String))
                            If String.IsNullOrWhiteSpace(display) Then display = n
                            Dim dll As String = TryCast(k.GetValue("ServiceDll"), String)
                            Using par = k.OpenSubKey("Parameters")
                                If par IsNot Nothing AndAlso String.IsNullOrEmpty(dll) Then dll = TryCast(par.GetValue("ServiceDll"), String)
                            End Using
                            l.Add(New StartupItem With {
                                .Kind = StartupKind.Service, .Name = display, .ServiceName = n, .Command = image,
                                .ServiceDll = Environment.ExpandEnvironmentVariables(If(dll, "")),
                                .StartType = StartTypeName(start, delayed), .Enabled = start <> 4,
                                .Source = "Service"})
                        End Using
                    Catch
                    End Try
                Next
            End Using
        Catch ex As Exception
            Log.Write("Could not read the services", ex)
        End Try
    End Sub

    ''' <summary>
    ''' Disables a service (its start type is saved first) or enables it again with the start type it had.
    ''' The change takes effect from the next start of Windows; a running service keeps running until then.
    ''' </summary>
    Private Sub SetServiceEnabled(it As StartupItem, enabled As Boolean)
        Dim s = AppSettings.Current
        Dim target As String
        If enabled Then
            target = "auto"
            Dim saved As String = Nothing
            If s.ServiceStartBackup.TryGetValue(it.ServiceName, saved) AndAlso saved <> "" AndAlso saved <> "disabled" Then target = saved
        Else
            If it.StartType <> "disabled" Then s.ServiceStartBackup(it.ServiceName) = it.StartType
            target = "disabled"
        End If
        RunSc("config """ & it.ServiceName.Replace("""", "") & """ start= " & target)
        If enabled Then s.ServiceStartBackup.Remove(it.ServiceName)
        s.Save()
        it.StartType = target
        it.Enabled = enabled
        Log.Write("Service " & it.ServiceName & " start type set to " & target)
    End Sub

    Private Sub RunSc(args As String)
        Dim psi As New ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), args) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .RedirectStandardError = True}
        Using p = Process.Start(psi)
            Dim output As String = p.StandardOutput.ReadToEnd() & p.StandardError.ReadToEnd()
            p.WaitForExit(15000)
            If p.ExitCode <> 0 Then
                ' sc.exe prints e.g. "[SC] ChangeServiceConfig FAILED 5: Access is denied." (in the Windows language)
                Dim line As String = ""
                For Each x In output.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries)
                    If x.Trim() <> "" Then line = x.Trim()
                Next
                Throw New InvalidOperationException(Lang.Tr("Windows refused the change ({0}). Some services are protected by Windows.", line))
            End If
        End Using
    End Sub
End Module
