Imports System.IO

''' <summary>
''' Every external tool Nipsis downloads is kept in a "tools" folder next to Nipsis.exe (e.g. C:\Program Files\Nipsis\tools),
''' never in the user profile or a temporary folder. Tools placed there are also used before the ones Windows has.
''' </summary>
Public Module AppTools

    Public Function ToolsFolder() As String
        Return Path.Combine(AppContext.BaseDirectory, "tools")
    End Function

    ''' <summary>The tools folder, created if needed.</summary>
    Public Function EnsureToolsFolder() As String
        Return Directory.CreateDirectory(ToolsFolder()).FullName
    End Function

    ''' <summary>A tool in the tools folder (or one subfolder below it), or "" when it is not there.</summary>
    Public Function FindTool(exeName As String) As String
        Dim dir As String = ToolsFolder()
        If Not Directory.Exists(dir) Then Return ""
        Dim direct As String = Path.Combine(dir, exeName)
        If File.Exists(direct) Then Return direct
        Try
            For Each sub_ In Directory.GetDirectories(dir)
                Dim p As String = Path.Combine(sub_, exeName)
                If File.Exists(p) Then Return p
            Next
        Catch
        End Try
        Return ""
    End Function
End Module
